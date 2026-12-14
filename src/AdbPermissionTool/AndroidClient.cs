using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace AdbPermissionTool;

internal sealed class AndroidException(string message) : Exception(message);
internal record CommandResult(int ExitCode, string Output, string Error)
{
    public string Message => string.IsNullOrWhiteSpace(Error) ? Output.Trim() : Error.Trim();
}

internal sealed class AndroidClient
{
    private static readonly string[] SuccessStates = ["allow", "allowed", "foreground"];
    private static readonly string[] DeniedStates = ["ignore", "deny", "errored"];
    private const string AndroidPermission = "android.permission.";
    private string? adb;

    public async Task<IReadOnlyList<Device>> DiscoverAsync(CancellationToken cancel)
    {
        adb = LocateAdb() ?? throw new AndroidException(
            "找不到 adb.exe。请安装 Android Platform-Tools，然后在程序目录的 adb-path.txt 中填写 adb.exe 的完整路径。");
        return AndroidParsing.Devices((await RunAsync(["devices", "-l"], cancel)).Output);
    }

    public async Task<(IReadOnlyList<DeviceUser> Users, int Current, int Api,
        Dictionary<string, Definition> Definitions)> DescribeAsync(Device device, CancellationToken cancel)
    {
        Task<CommandResult> usersTask = ShellAsync(device, cancel, "pm", "list", "users");
        Task<CommandResult> currentTask = ShellAsync(device, cancel, "am", "get-current-user");
        Task<CommandResult> apiTask = ShellAsync(device, cancel, "getprop", "ro.build.version.sdk");
        Task<CommandResult> definitionsTask = ShellAsync(device, cancel, "pm", "list", "permissions", "-g", "-f");
        Task<CommandResult> protectionTask = ShellAsync(device, cancel, "dumpsys", "package", "permissions");
        await Task.WhenAll(usersTask, currentTask, apiTask, definitionsTask, protectionTask);
        int.TryParse((await currentTask).Output.Trim(), out int current);
        int api = int.TryParse((await apiTask).Output.Trim(), out int value) ? value : 23;
        var users = AndroidParsing.Users((await usersTask).Output);
        if (!users.Any(user => user.Id == current)) users.Add(new DeviceUser(current, $"用户 {current}"));
        var definitions = AndroidParsing.Definitions((await definitionsTask).Output);
        // Some ROMs omit the dangerous group from pm list permissions -f.
        AndroidParsing.MergeProtectionLevels((await protectionTask).Output, definitions);
        return (users.OrderBy(user => user.Id).ToArray(), current, api, definitions);
    }

    public async Task<IReadOnlyList<InstalledApp>> AppsAsync(Device device, int user,
        CancellationToken cancel)
    {
        var userId = Id(user);
        Task<CommandResult> all = ShellAsync(device, cancel, "pm", "list", "packages", "--user", userId);
        Task<CommandResult> system = ShellAsync(device, cancel, "pm", "list", "packages", "-s", "--user", userId);
        var packages = AndroidParsing.Packages((await all).Output);
        var systemPackages = AndroidParsing.Packages((await system).Output);
        var labels = packages.Count > 0 ? await ReadLabelsAsync(device, userId, cancel) : [];
        return packages.Select(package =>
            new InstalledApp(package, labels.GetValueOrDefault(package, package), systemPackages.Contains(package)))
            .OrderBy(app => app.Label, StringComparer.Create(CultureInfo.GetCultureInfo("zh-CN"), true))
            .ThenBy(app => app.Package, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task<AppPermissions> PermissionsAsync(Device device, int user, int api, InstalledApp app,
        IReadOnlyDictionary<string, Definition> definitions, CancellationToken cancel)
    {
        RequireId(app.Package);
        string userId = Id(user);
        string package = app.Package;
        Task<CommandResult> dump = ShellAsync(device, cancel, "dumpsys", "package", package);
        Task<string> ops = ReadOptionalAsync(device, cancel, "cmd", "appops", "get", "--user", userId, package);
        Task<string> uidOps = ReadOptionalAsync(device, cancel, "cmd", "appops", "get", "--user", userId, "--uid", package);
        await Task.WhenAll(dump, ops, uidOps);
        PackagePermissions permissions = AndroidParsing.ReadPackage((await dump).Output, package, user);
        string uidModes = await uidOps;
        string packageModes = await ops;
        string ReadOp(string operation) =>
            AndroidParsing.AppOp(uidModes, operation) is { } uid and not "default" ? uid :
                AndroidParsing.AppOp(packageModes, operation) ?? "default";
        var entries = new List<PermissionEntry>();
        foreach (string name in permissions.Requested.Order(StringComparer.Ordinal))
        {
            definitions.TryGetValue(name, out var definition);
            permissions.States.TryGetValue(name, out var grant);
            entries.Add(BuildPermission(name, definition, grant, permissions.TargetSdk, ReadOp));
        }

        var specialTasks = SpecialPermissions.All.Where(item => api >= item.MinimumApi)
            .Where(item => item.DeclaredAs is null || permissions.Requested.Contains(AndroidPermission + item.DeclaredAs) ||
                (item.Id == "overlay" && permissions.Requested.Contains(AndroidPermission + "SYSTEM_OVERLAY_WINDOW")))
            .Select(async item =>
            {
                if (item.ServiceAction is { } service && !await HasServiceAsync(device, userId, package, service, cancel))
                    return null;
                return await BuildSpecialAsync(device, userId, package, item, ReadOp, cancel);
            });
        entries.AddRange((await Task.WhenAll(specialTasks)).OfType<PermissionEntry>());
        return new AppPermissions(entries, permissions.TargetSdk, permissions.Version);
    }

    public async Task ChangeAsync(Device device, int user, InstalledApp app,
        PermissionEntry permission, bool grant, CancellationToken cancel)
    {
        RequireId(app.Package);
        RequireId(permission.Id);
        await ShellAsync(device, cancel, "pm", grant ? "grant" : "revoke", "--user", Id(user), app.Package, permission.Id);
    }

    public Task OpenSettingsAsync(Device device, int user, InstalledApp app, SpecialAccess? item,
        CancellationToken cancel) => OpenSettingsCoreAsync(device, user, app, item, cancel);

    private async Task OpenSettingsCoreAsync(Device device, int user, InstalledApp app,
        SpecialAccess? item, CancellationToken cancel)
    {
        RequireId(app.Package);
        async Task<bool> Open(string action, params string[] extras)
        {
            var result = await ShellAsync(device, cancel,
                ["am", "start", "--user", Id(user), "-a", SpecialPermissions.Prefix + action, .. extras],
                allowFailure: true);
            return result.ExitCode == 0 && !result.Output.Contains("Error", StringComparison.OrdinalIgnoreCase);
        }

        if (item is not null)
        {
            string[] extras = item.PackageUri ? ["-d", "package:" + app.Package]
                : item.Id == "notifications" ? ["--es", "android.provider.extra.APP_PACKAGE", app.Package] : [];
            if (await Open(item.Action, extras)) return;
            if (item.PackageUri && await Open(item.Action)) return;
            if (item.Id == "all-files" && await Open("MANAGE_ALL_FILES_ACCESS_PERMISSION")) return;
        }
        if (!await Open("APPLICATION_DETAILS_SETTINGS", "-d", "package:" + app.Package))
            throw new AndroidException("手机无法打开此设置页，请在手机上手动打开应用信息。");
        if (item is not null)
            throw new AndroidException("这个系统没有对应的专用设置入口，已打开应用信息。");
    }

    private static PermissionEntry BuildPermission(string name, Definition? definition, GrantState? grant,
        int target, Func<string, string> appOp)
    {
        string protection = definition?.Protection ?? "";
        string protectionBase = protection.Split('|')[0];
        string shortName = name.StartsWith(AndroidPermission, StringComparison.Ordinal)
            ? name[AndroidPermission.Length..] : name;
        string deviceLabel = definition?.Label ?? "";
        bool legacyStorage = name is AndroidPermission + "READ_EXTERNAL_STORAGE" or AndroidPermission + "WRITE_EXTERNAL_STORAGE";
        string label = legacyStorage || deviceLabel.Length == 0 ? SpecialPermissions.FriendlyLabel(shortName) : deviceLabel;
        bool runtime = protectionBase == "dangerous";
        bool development = protection.Split('|').Contains("development");
        string kind = protectionBase switch
        {
            "dangerous" => "运行时权限",
            "normal" => "安装时权限",
            "signature" or "signatureOrSystem" => development ? "ADB 开发权限" : "签名权限",
            "internal" => "系统权限",
            _ when development => "ADB 开发权限",
            _ => "未识别权限"
        };
        string flags = grant?.Flags ?? "";
        bool policy = flags.Contains("POLICY_FIXED", StringComparison.Ordinal);
        bool system = flags.Contains("SYSTEM_FIXED", StringComparison.Ordinal);
        bool legacy = runtime && target is > 0 and < 23;
        bool canChange = (runtime || development) && !policy && !system && !legacy;
        string state = grant?.Granted switch { true => "已授予", false => "未授予", _ => runtime ? "未授予" : "未报告" };
        bool? granted = grant?.Granted ?? (runtime ? false : null);
        var notes = new List<string>();
        if (legacyStorage && deviceLabel.Length > 0 && deviceLabel != label)
            notes.Add($"系统名称：{deviceLabel}");
        if (definition is { Description.Length: > 0 }) notes.Add(definition.Description);
        if (protection.Length > 0) notes.Add($"保护级别 {protection}");
        if (policy || system) notes.Add(policy ? "由设备策略固定。" : "由系统固定。");
        if (legacy) notes.Add("旧版应用的兼容权限，请在手机设置里管理。");
        if (flags.Length > 0) notes.Add($"Android 标记 {flags}");
        if (name.StartsWith(AndroidPermission, StringComparison.Ordinal) &&
            SpecialPermissions.RuntimeOps.TryGetValue(shortName, out string? operation))
        {
            string mode = appOp(operation);
            if (granted is true && DeniedStates.Contains(mode)) state = "已授予，系统仍限制";
            if (granted is true && mode == "foreground") state = "已授予，仅前台可用";
            if (mode != "default") notes.Add($"AppOps {operation} = {mode}");
        }
        return new PermissionEntry(name, label, kind, state, string.Join(Environment.NewLine, notes),
            granted, canChange, DeviceLabel: deviceLabel);
    }

    private async Task<PermissionEntry> BuildSpecialAsync(Device device, string user, string package,
        SpecialAccess item, Func<string, string> appOp, CancellationToken cancel)
    {
        string state = "在手机设置中查看";
        bool? enabled = null;
        if (item.Check == AccessCheck.AppOp && item.Operation is { } op)
        {
            string mode = appOp(op);
            enabled = SuccessStates.Contains(mode) ? true : DeniedStates.Contains(mode) ? false : item.DefaultAllowed;
            state = enabled switch { true => "已开启", false => "未开启", _ => "由系统决定" };
        }
        else if (item.Check == AccessCheck.Battery)
        {
            string whitelist = await ReadOptionalAsync(device, cancel, "dumpsys", "deviceidle", "whitelist");
            if (whitelist.Length > 0)
                enabled = AndroidParsing.Lines(whitelist).Any(line => line.Split(',') is ["system" or "user", var name, ..] && name == package);
        }
        else if (item.Check is AccessCheck.Accessibility or AccessCheck.NotificationListener or AccessCheck.InputMethod)
        {
            string key = item.Check switch
            {
                AccessCheck.Accessibility => "enabled_accessibility_services",
                AccessCheck.NotificationListener => "enabled_notification_listeners",
                _ => "enabled_input_methods"
            };
            string value = await ReadOptionalAsync(device, cancel, "settings", "--user", user, "get", "secure", key);
            if (value.Length > 0) enabled = value.Split(':').Any(part => part.StartsWith(package + "/", StringComparison.Ordinal));
        }
        if (enabled.HasValue) state = enabled.Value ? "已开启" : "未开启";
        return new PermissionEntry("settings:" + item.Id, item.Label, "特殊访问", state, item.Detail, enabled, Special: item);
    }

    private async Task<bool> HasServiceAsync(Device device, string user, string package,
        string action, CancellationToken cancel)
    {
        string output = await ReadOptionalAsync(device, cancel, "cmd", "package", "query-services",
            "--brief", "--user", user, "-a", action, "-p", package);
        return AndroidParsing.Lines(output).Any(line => line.StartsWith(package + "/", StringComparison.Ordinal));
    }

    private async Task<Dictionary<string, string>> ReadLabelsAsync(Device device, string user,
        CancellationToken cancel)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        string dex = Path.Combine(AppContext.BaseDirectory, "app-labels.dex");
        if (!File.Exists(dex)) return labels;
        string remote = $"/data/local/tmp/adbpermission-{Guid.NewGuid():N}.dex";
        try
        {
            var push = await RunAsync(["-s", device.Serial, "push", dex, remote], cancel, allowFailure: true);
            if (push.ExitCode != 0) return labels;
            var output = await RunAsync(["-s", device.Serial, "shell",
                $"chmod 444 {remote} && CLASSPATH={remote} app_process /system/bin AppLabels {user}"],
                cancel, allowFailure: true, seconds: 15);
            if (output.ExitCode != 0) return labels;
            foreach (string line in AndroidParsing.Lines(output.Output))
            {
                var pair = line.Split('\t', 2);
                if (pair.Length != 2 || !AndroidParsing.IsId(pair[0])) continue;
                try
                {
                    string name = Encoding.UTF8.GetString(Convert.FromBase64String(pair[1])).Trim();
                    if (name.Length > 0) labels[pair[0]] = string.Join(" ", name.Split((char[]?)null,
                        StringSplitOptions.RemoveEmptyEntries));
                }
                catch (FormatException) { }
            }
        }
        catch (AndroidException) { }
        finally
        {
            try { await ShellAsync(device, CancellationToken.None, ["rm", "-f", remote], allowFailure: true, seconds: 4); }
            catch (AndroidException) { }
        }
        return labels;
    }

    private static string? LocateAdb()
    {
        string? configured = Environment.GetEnvironmentVariable("ADB_PERMISSION_ADB");
        string? sdk = Environment.GetEnvironmentVariable("ANDROID_HOME") ??
            Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
        var candidates = new List<string?>
        {
            configured,
            Path.Combine(AppContext.BaseDirectory, "adb", "adb.exe"),
            Path.Combine(AppContext.BaseDirectory, "adb.exe"),
            ReadLocalAdbPath(),
            sdk is null ? null : Path.Combine(sdk, "platform-tools", "adb.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Android", "Sdk", "platform-tools", "adb.exe")
        };
        foreach (string path in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            if (!string.IsNullOrWhiteSpace(path)) candidates.Add(Path.Combine(path.Trim('"'), "adb.exe"));
        return candidates.FirstOrDefault(File.Exists);
    }

    private static string? ReadLocalAdbPath()
    {
        try
        {
            string path = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "adb-path.txt")).Trim();
            return Path.IsPathFullyQualified(path) ? path : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private async Task<string> ReadOptionalAsync(Device device, CancellationToken cancel, params string[] args)
    {
        var result = await ShellAsync(device, cancel, args, allowFailure: true);
        return result.ExitCode == 0 ? result.Output.Trim() : "";
    }

    private Task<CommandResult> ShellAsync(Device device, CancellationToken cancel, params string[] args) =>
        ShellAsync(device, cancel, args, allowFailure: false);

    private Task<CommandResult> ShellAsync(Device device, CancellationToken cancel, string[] args,
        bool allowFailure, int seconds = 20) =>
        RunAsync(["-s", device.Serial, "shell", .. args], cancel, allowFailure, seconds);

    private async Task<CommandResult> RunAsync(string[] args, CancellationToken cancel,
        bool allowFailure = false, int seconds = 20)
    {
        if (adb is null) throw new AndroidException("请先检测手机连接。");
        var start = new ProcessStartInfo(adb)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        Process? started;
        try { started = Process.Start(start); }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new AndroidException($"无法启动 ADB：{exception.Message}");
        }
        using var process = started ?? throw new AndroidException("无法启动 ADB。");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await Task.WhenAll(process.WaitForExitAsync(timeout.Token), stdout, stderr);
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: false); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            cancel.ThrowIfCancellationRequested();
            throw new AndroidException("手机响应超时。请检查 USB 连接和手机上的调试授权。");
        }
        var result = new CommandResult(process.ExitCode, await stdout, await stderr);
        if (!allowFailure && result.ExitCode != 0)
        {
            string message = result.Message.Length == 0 ? $"ADB 返回错误 {result.ExitCode}" : result.Message;
            throw new AndroidException(message.Length > 1400 ? message[..1400] : message);
        }
        return result;
    }

    private static void RequireId(string value)
    {
        if (!AndroidParsing.IsId(value)) throw new AndroidException("Android 返回了无法识别的包名或权限名。");
    }

    private static string Id(int user) => user.ToString(CultureInfo.InvariantCulture);
}
