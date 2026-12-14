using System.Text.RegularExpressions;

namespace AdbPermissionTool;

internal static partial class AndroidParsing
{
    public static IEnumerable<string> Lines(string text) =>
        text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public static List<Device> Devices(string text)
    {
        var result = new List<Device>();
        foreach (var line in Lines(text))
        {
            var match = DeviceLine().Match(line);
            if (match.Success)
                result.Add(new Device(match.Groups["serial"].Value, match.Groups["state"].Value,
                    DeviceModel().Match(line).Groups[1].Value));
        }
        return result;
    }

    public static List<DeviceUser> Users(string output)
    {
        var result = new List<DeviceUser>();
        foreach (Match match in UserLine().Matches(output))
        {
            if (int.TryParse(match.Groups[1].Value, out int id))
                result.Add(new DeviceUser(id, match.Groups[2].Value));
        }
        return result;
    }

    public static HashSet<string> Packages(string output) => Lines(output)
        .Where(line => line.StartsWith("package:", StringComparison.Ordinal))
        .Select(line => line[8..].Trim()).Where(IsId).ToHashSet(StringComparer.Ordinal);

    public static bool IsId(string value) => Identifier().IsMatch(value);

    public static Dictionary<string, Definition> Definitions(string output)
    {
        var result = new Dictionary<string, Definition>(StringComparer.Ordinal);
        string id = "", label = "", description = "";
        foreach (var line in Lines(output))
        {
            if (line.StartsWith("+ permission:", StringComparison.Ordinal) ||
                line.StartsWith("permission:", StringComparison.Ordinal))
            {
                id = line[(line.IndexOf(':') + 1)..];
                label = description = "";
            }
            else if (line.StartsWith("label:", StringComparison.Ordinal))
                label = AbsentAsEmpty(line[6..]);
            else if (line.StartsWith("description:", StringComparison.Ordinal))
                description = AbsentAsEmpty(line[12..]);
            else if (IsId(id) && line.StartsWith("protectionLevel:", StringComparison.Ordinal))
                result[id] = new Definition(line["protectionLevel:".Length..].Trim(), label, description);
        }
        return result;
    }

    public static void MergeProtectionLevels(string output, Dictionary<string, Definition> definitions)
    {
        string name = "";
        foreach (string line in Lines(output))
        {
            if (line.StartsWith("Permission [", StringComparison.Ordinal))
            {
                int end = line.IndexOf(']');
                name = end > 12 ? line[12..end] : "";
            }
            else if (IsId(name) && ProtectionLevel().Match(line) is { Success: true } match)
            {
                string protection = match.Groups[1].Value;
                if (definitions.TryGetValue(name, out var definition))
                    definitions[name] = definition with { Protection = protection };
                else definitions[name] = new Definition(protection, "", "");
                name = "";
            }
        }
    }

    public static PackagePermissions ReadPackage(string output, string package, int user)
    {
        const int Requested = 1, Install = 2, Runtime = 3;
        var result = new PackagePermissions();
        bool inPackage = false, found = false, thisUser = false;
        int section = 0;
        foreach (string raw in output.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (raw.Length > 0 && !char.IsWhiteSpace(raw[0]) && inPackage) break;
            if (line.StartsWith("Package [", StringComparison.Ordinal))
            {
                if (inPackage) break;
                inPackage = line.StartsWith($"Package [{package}]", StringComparison.Ordinal);
                found |= inPackage;
                section = 0;
                continue;
            }
            if (!inPackage) continue;
            if (line.StartsWith("versionCode=", StringComparison.Ordinal) &&
                int.TryParse(TargetSdk().Match(line).Groups[1].Value, out int sdk)) result.TargetSdk = sdk;
            if (line.StartsWith("versionName=", StringComparison.Ordinal)) result.Version = line[12..];
            if (line.StartsWith("User ", StringComparison.Ordinal) && UserSection().IsMatch(line))
            {
                thisUser = line.StartsWith($"User {user}:", StringComparison.Ordinal);
                section = 0;
                continue;
            }
            if (line is "requested permissions:" or "implicit permissions:")
            {
                section = Requested;
                continue;
            }
            if (line == "install permissions:")
            {
                section = Install;
                continue;
            }
            if (line == "runtime permissions:")
            {
                section = thisUser ? Runtime : 0;
                continue;
            }
            if (section == Requested && IsId(line))
                result.Requested.Add(line);
            else if (section is Install or Runtime)
            {
                Match grant = GrantLine().Match(line);
                if (grant.Success)
                {
                    string name = grant.Groups[1].Value;
                    if (section == Runtime || !result.States.ContainsKey(name))
                        result.States[name] = new GrantState(grant.Groups[2].Value == "true", grant.Groups[3].Value);
                }
            }
            if (line.EndsWith(':')) section = 0;
        }
        if (!found) throw new AndroidException("手机上找不到此应用，请刷新应用列表。");
        return result;
    }

    public static string? AppOp(string text, string operation)
    {
        string? package = null, uid = null;
        foreach (string original in Lines(text))
        {
            bool uidLine = original.StartsWith("Uid mode: ", StringComparison.Ordinal);
            string line = uidLine ? original[10..] : original;
            if (!line.StartsWith(operation + ":", StringComparison.Ordinal)) continue;
            string value = line[(operation.Length + 1)..].Trim().Split(new[] { ';', ' ', '\t' }, 2)[0];
            if (uidLine) uid = value;
            else package = value;
        }
        return uid is not null and not "default" ? uid : package ?? uid;
    }

    private static string AbsentAsEmpty(string text) => text is "null" or "(null)" ? "" : text.Trim();

    [GeneratedRegex(@"^(?<serial>\S+)\s+(?<state>device|unauthorized|offline|recovery|sideload|bootloader|host|no permissions)(?:\s|$)")]
    private static partial Regex DeviceLine();
    [GeneratedRegex(@"\bmodel:(\S+)")]
    private static partial Regex DeviceModel();
    [GeneratedRegex(@"UserInfo\{(\d+):([^}\r\n]*):[0-9a-fA-F]+\}")]
    private static partial Regex UserLine();
    [GeneratedRegex(@"\A[A-Za-z0-9_][A-Za-z0-9_.]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();
    [GeneratedRegex(@"\btargetSdk=(\d+)")]
    private static partial Regex TargetSdk();
    [GeneratedRegex(@"\bprot=(\S+)")]
    private static partial Regex ProtectionLevel();
    [GeneratedRegex(@"^User \d+:")]
    private static partial Regex UserSection();
    [GeneratedRegex(@"^([A-Za-z0-9_.]+): granted=(true|false)(?:, flags=\[([^\]]*)\])?")]
    private static partial Regex GrantLine();
}
