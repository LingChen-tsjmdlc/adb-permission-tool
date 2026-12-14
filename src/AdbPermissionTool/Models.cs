namespace AdbPermissionTool;

internal record Device(string Serial, string State, string Model)
{
    public string StateText => State switch
    {
        "device" => "已连接",
        "unauthorized" => "等待 USB 调试授权",
        "offline" => "设备离线",
        "recovery" => "恢复模式",
        "sideload" => "ADB Sideload",
        "no permissions" => "电脑无权访问设备",
        _ => State
    };

    public override string ToString() =>
        $"{(string.IsNullOrEmpty(Model) ? Serial : $"{Model.Replace('_', ' ')} · {Serial}")}  /  {StateText}";
}

internal record InstalledApp(string Package, string Label, bool IsSystem)
{
    public string SearchText => $"{Label} {Package}";
}

internal record DeviceUser(int Id, string Name)
{
    public override string ToString() => $"{Name} ({Id})";
}

internal record Definition(string Protection, string Label, string Description);

internal record PermissionEntry(
    string Id, string Label, string Kind, string State, string Description,
    bool? Granted = null, bool CanChange = false, SpecialAccess? Special = null, string DeviceLabel = "")
{
    public bool MatchesSearch(string term) =>
        Label.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
        DeviceLabel.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
        Id.Contains(term, StringComparison.OrdinalIgnoreCase);
}

internal record AppPermissions(IReadOnlyList<PermissionEntry> Items, int TargetSdk, string Version);

internal record GrantState(bool Granted, string Flags);

internal sealed class PackagePermissions
{
    public HashSet<string> Requested { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, GrantState> States { get; } = new(StringComparer.Ordinal);
    public int TargetSdk { get; set; }
    public string Version { get; set; } = "";
}

internal enum AccessCheck { AppOp, Battery, Accessibility, NotificationListener, InputMethod, Vpn, Unknown }

internal record SpecialAccess(string Id, string Label, string Action, bool PackageUri, string Detail,
    AccessCheck Check = AccessCheck.AppOp, string? Operation = null, string? DeclaredAs = null,
    string? ServiceAction = null, int MinimumApi = 23, bool? DefaultAllowed = null);
