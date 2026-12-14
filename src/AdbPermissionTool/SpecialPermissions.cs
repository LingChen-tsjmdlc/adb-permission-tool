namespace AdbPermissionTool;

internal static class SpecialPermissions
{
    public const string Prefix = "android.settings.";

    public static readonly SpecialAccess[] All =
    [
        new("overlay", "悬浮窗", "action.MANAGE_OVERLAY_PERMISSION", true, "允许在其他应用上方显示内容。",
            Operation: "SYSTEM_ALERT_WINDOW", DeclaredAs: "SYSTEM_ALERT_WINDOW"),
        new("all-files", "所有文件访问", "MANAGE_APP_ALL_FILES_ACCESS_PERMISSION", true,
            "访问共享存储中的文件。旧版「文件」权限在权限列表中单独显示。",
            Operation: "MANAGE_EXTERNAL_STORAGE", DeclaredAs: "MANAGE_EXTERNAL_STORAGE", MinimumApi: 30),
        new("unknown-sources", "安装未知来源应用", "MANAGE_UNKNOWN_APP_SOURCES", true,
            "允许此应用请求安装其他 APK。", Operation: "REQUEST_INSTALL_PACKAGES",
            DeclaredAs: "REQUEST_INSTALL_PACKAGES", MinimumApi: 26),
        new("write-settings", "修改系统设置", "action.MANAGE_WRITE_SETTINGS", true,
            "修改亮度等系统设置。", Operation: "WRITE_SETTINGS", DeclaredAs: "WRITE_SETTINGS"),
        new("usage", "使用情况访问", "USAGE_ACCESS_SETTINGS", true,
            "访问应用使用统计。部分系统会先打开应用列表。",
            Operation: "GET_USAGE_STATS", DeclaredAs: "PACKAGE_USAGE_STATS"),
        new("exact-alarm", "闹钟和提醒", "REQUEST_SCHEDULE_EXACT_ALARM", true,
            "允许安排精确闹钟。系统豁免和默认策略会影响实际状态。",
            Operation: "SCHEDULE_EXACT_ALARM", DeclaredAs: "SCHEDULE_EXACT_ALARM", MinimumApi: 31),
        new("full-screen", "全屏通知", "MANAGE_APP_USE_FULL_SCREEN_INTENT", true,
            "允许应用在符合条件时显示全屏通知。", Operation: "USE_FULL_SCREEN_INTENT",
            DeclaredAs: "USE_FULL_SCREEN_INTENT", MinimumApi: 34),
        new("battery", "电池优化豁免", "IGNORE_BATTERY_OPTIMIZATION_SETTINGS", false,
            "在系统列表里查看或调整此应用的电池优化豁免。", AccessCheck.Battery),
        new("notifications", "应用通知设置", "APP_NOTIFICATION_SETTINGS", false,
            "查看应用和各通知类别的开关。", AccessCheck.Unknown, MinimumApi: 26),
        new("accessibility", "无障碍服务", "ACCESSIBILITY_SETTINGS", false,
            "在系统列表里查看此应用的无障碍服务。", AccessCheck.Accessibility,
            ServiceAction: "android.accessibilityservice.AccessibilityService"),
        new("notification-listener", "通知读取", "ACTION_NOTIFICATION_LISTENER_SETTINGS", false,
            "允许服务读取其他应用的通知。", AccessCheck.NotificationListener,
            ServiceAction: "android.service.notification.NotificationListenerService"),
        new("input", "输入法", "INPUT_METHOD_SETTINGS", false,
            "在系统设置里管理此应用提供的输入法。", AccessCheck.InputMethod,
            ServiceAction: "android.view.InputMethod"),
        new("vpn", "VPN 配置", "VPN_SETTINGS", false,
            "查看系统的 VPN 配置。VPN 建立授权也可能需要应用发起。", AccessCheck.Vpn,
            ServiceAction: "android.net.VpnService"),
        new("picture-in-picture", "画中画", "PICTURE_IN_PICTURE_SETTINGS", true,
            "在系统设置里查看此应用的画中画开关。", Operation: "PICTURE_IN_PICTURE",
            MinimumApi: 26, DefaultAllowed: true),
    ];

    public static readonly Dictionary<string, string> RuntimeOps = new(StringComparer.Ordinal)
    {
        ["CAMERA"] = "CAMERA", ["RECORD_AUDIO"] = "RECORD_AUDIO", ["ACCESS_FINE_LOCATION"] = "FINE_LOCATION",
        ["ACCESS_COARSE_LOCATION"] = "COARSE_LOCATION", ["POST_NOTIFICATIONS"] = "POST_NOTIFICATION",
        ["READ_EXTERNAL_STORAGE"] = "READ_EXTERNAL_STORAGE", ["WRITE_EXTERNAL_STORAGE"] = "WRITE_EXTERNAL_STORAGE",
        ["READ_MEDIA_IMAGES"] = "READ_MEDIA_IMAGES", ["READ_MEDIA_VIDEO"] = "READ_MEDIA_VIDEO",
        ["READ_MEDIA_AUDIO"] = "READ_MEDIA_AUDIO", ["READ_MEDIA_VISUAL_USER_SELECTED"] = "READ_MEDIA_VISUAL_USER_SELECTED",
        ["READ_CONTACTS"] = "READ_CONTACTS", ["WRITE_CONTACTS"] = "WRITE_CONTACTS",
        ["READ_CALENDAR"] = "READ_CALENDAR", ["WRITE_CALENDAR"] = "WRITE_CALENDAR",
        ["READ_CALL_LOG"] = "READ_CALL_LOG", ["WRITE_CALL_LOG"] = "WRITE_CALL_LOG",
        ["READ_SMS"] = "READ_SMS", ["SEND_SMS"] = "SEND_SMS", ["READ_PHONE_STATE"] = "READ_PHONE_STATE",
        ["CALL_PHONE"] = "CALL_PHONE", ["BLUETOOTH_CONNECT"] = "BLUETOOTH_CONNECT",
        ["BLUETOOTH_SCAN"] = "BLUETOOTH_SCAN", ["BLUETOOTH_ADVERTISE"] = "BLUETOOTH_ADVERTISE",
        ["ACTIVITY_RECOGNITION"] = "ACTIVITY_RECOGNITION", ["ANSWER_PHONE_CALLS"] = "ANSWER_PHONE_CALLS"
    };

    public static string FriendlyLabel(string shortName) => shortName switch
    {
        "READ_EXTERNAL_STORAGE" => "文件权限 · 读取（旧版）",
        "WRITE_EXTERNAL_STORAGE" => "文件权限 · 写入（旧版）",
        "READ_MEDIA_IMAGES" => "照片",
        "READ_MEDIA_VIDEO" => "视频",
        "READ_MEDIA_AUDIO" => "音乐和音频",
        "READ_MEDIA_VISUAL_USER_SELECTED" => "选定的照片和视频",
        "ACCESS_BACKGROUND_LOCATION" => "后台定位",
        "ACCESS_COARSE_LOCATION" => "大致位置",
        "ACCESS_FINE_LOCATION" => "精确位置",
        "POST_NOTIFICATIONS" => "发送通知",
        "QUERY_ALL_PACKAGES" => "查看已安装应用",
        _ => shortName
    };
}
