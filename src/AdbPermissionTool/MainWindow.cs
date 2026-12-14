using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace AdbPermissionTool;

internal sealed class MainWindow : Window
{
    private readonly AndroidClient client;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Grid root = new();
    private readonly ComboBox devices = Picker("Android 设备", 215);
    private readonly ComboBox users = Picker("Android 用户", 118);
    private readonly Button refresh = new() { Content = "刷新" };
    private readonly ProgressRing progress = new() { Width = 17, Height = 17, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox search = new() { PlaceholderText = "搜索应用名称或包名" };
    private readonly TextBox filter = new() { PlaceholderText = "搜索权限" };
    private readonly ToggleSwitch system = new() { Header = "系统应用", OnContent = "显示", OffContent = "隐藏" };
    private readonly ComboBox kinds = Picker("权限类型", 120);
    private readonly ListView apps = new() { SelectionMode = ListViewSelectionMode.Single };
    private readonly ListView permissions = new() { SelectionMode = ListViewSelectionMode.Single };
    private readonly TextBlock count = Text("", 12);
    private readonly TextBlock title = Text("选择一个应用", 25);
    private readonly TextBlock subtitle = Text("连接手机后，从左侧搜索应用。", 13);
    private readonly TextBlock status = Text("", 12);
    private readonly TextBlock detailsTitle = Text("权限详情", 14);
    private readonly TextBlock details = Text("", 12);
    private readonly Button settings = new() { Content = "应用信息" };
    private readonly Button revoke = new() { Content = "撤销" };
    private readonly Button grant = new() { Content = "授予" };

    private Device? device;
    private InstalledApp? currentApp;
    private int user;
    private int api;
    private IReadOnlyDictionary<string, Definition> definitions = new Dictionary<string, Definition>(StringComparer.Ordinal);
    private IReadOnlyList<InstalledApp> allApps = [];
    private IReadOnlyList<PermissionEntry> allPermissions = [];
    private bool rebuilding;
    private bool busy;
    private bool closed;

    public MainWindow(AndroidClient client)
    {
        this.client = client;
        Title = "ADB 权限管理器";
        if (Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported()) SystemBackdrop = new MicaBackdrop();
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 920;
            presenter.PreferredMinimumHeight = 590;
        }
        AppWindow.Resize(new SizeInt32(1190, 775));
        Content = Build();
        root.Loaded += async (_, _) => await RefreshAsync();
        Closed += (_, _) => { closed = true; lifetime.Cancel(); };
        refresh.Click += async (_, _) => await RefreshAsync();
        devices.SelectionChanged += async (_, _) =>
        {
            if (!rebuilding) await RunAsync("正在读取设备…", () => LoadDeviceAsync(devices.SelectedItem as Device));
        };
        users.SelectionChanged += async (_, _) =>
        {
            if (!rebuilding && users.SelectedItem is DeviceUser selected && device is { } connected)
                await RunAsync("正在读取应用…", () => LoadAppsAsync(connected, selected.Id));
        };
        search.TextChanged += (_, _) => RenderApps();
        system.Toggled += (_, _) => RenderApps();
        apps.SelectionChanged += async (_, _) =>
        {
            if (rebuilding || busy) return;
            if (CurrentSelection is { } app)
                await RunAsync($"正在读取「{app.Label}」…", () => LoadPermissionsAsync(app));
            else ClearApp();
        };
        kinds.SelectionChanged += (_, _) => RenderPermissions();
        filter.TextChanged += (_, _) => RenderPermissions();
        permissions.SelectionChanged += (_, _) => UpdateDetails();
        grant.Click += async (_, _) => await ChangeAsync(true);
        revoke.Click += async (_, _) => await ChangeAsync(false);
        settings.Click += async (_, _) => await OpenSettingsAsync();
        var accelerator = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.F5 };
        accelerator.Invoked += async (_, args) => { args.Handled = true; await RefreshAsync(); };
        root.KeyboardAccelerators.Add(accelerator);
        UpdateButtons();
    }

    private UIElement Build()
    {
        root.Padding = new Thickness(24, 16, 24, 13);
        root.RowSpacing = 14;
        Rows(root, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto);

        var top = new Grid { ColumnSpacing = 14 };
        Columns(top, new GridLength(1, GridUnitType.Star), GridLength.Auto);
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        var mark = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(10),
            Background = Brush(0x156B5D), Child = new FontIcon { Glyph = "\uE968", Foreground = new SolidColorBrush(Colors.White), FontSize = 19 } };
        var brandTitle = Text("ADB 权限管理器", 21);
        brandTitle.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        brandTitle.VerticalAlignment = VerticalAlignment.Center;
        brand.Children.Add(mark);
        brand.Children.Add(brandTitle);
        top.Children.Add(brand);
        var connection = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, VerticalAlignment = VerticalAlignment.Center };
        connection.Children.Add(progress);
        connection.Children.Add(devices);
        connection.Children.Add(users);
        connection.Children.Add(refresh);
        Place(top, connection, 0, 1);
        root.Children.Add(top);

        var body = new Grid { ColumnSpacing = 14 };
        Columns(body, new GridLength(282), new GridLength(1, GridUnitType.Star));
        var sidebar = new Grid { RowSpacing = 10, Padding = new Thickness(15, 12, 15, 12) };
        Rows(sidebar, GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto);
        var appHeading = Text("应用", 17);
        appHeading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        sidebar.Children.Add(appHeading);
        Place(sidebar, search, 1);
        Place(sidebar, system, 2);
        Place(sidebar, apps, 3);
        Place(sidebar, count, 4);
        AutomationProperties.SetName(apps, "应用列表");
        AutomationProperties.SetName(search, "搜索应用");
        body.Children.Add(Card(sidebar));

        var work = new Grid { RowSpacing = 10, Padding = new Thickness(18, 14, 18, 14) };
        Rows(work, GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto,
            new GridLength(1, GridUnitType.Star), new GridLength(84), GridLength.Auto);
        title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        subtitle.Opacity = .70;
        work.Children.Add(title);
        Place(work, subtitle, 1);
        var filters = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        kinds.ItemsSource = new[] { "全部权限", "可修改", "特殊访问", "只读" };
        kinds.SelectedIndex = 0;
        filter.Width = 180;
        filters.Children.Add(kinds);
        filters.Children.Add(filter);
        Place(work, filters, 2);
        var header = PermissionGrid();
        header.Padding = new Thickness(12, 7, 12, 2);
        header.Opacity = .66;
        header.Children.Add(Text("权限", 12));
        Place(header, Text("类型", 12), 0, 1);
        Place(header, Text("状态", 12), 0, 2);
        Place(work, header, 3);
        AutomationProperties.SetName(permissions, "权限列表");
        Place(work, permissions, 4);

        var detailPanel = new Grid { RowSpacing = 4 };
        Rows(detailPanel, GridLength.Auto, new GridLength(1, GridUnitType.Star));
        detailsTitle.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        detailPanel.Children.Add(detailsTitle);
        details.TextWrapping = TextWrapping.Wrap;
        details.IsTextSelectionEnabled = true;
        details.Opacity = .76;
        Place(detailPanel, new ScrollViewer { Content = details, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 1);
        Place(work, detailPanel, 5);

        grant.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        foreach (var action in new[] { settings, revoke, grant }) { action.MinWidth = 81; actions.Children.Add(action); }
        Place(work, actions, 6);
        Place(body, Card(work), 0, 1);
        Place(root, body, 1);
        status.Opacity = .76;
        Place(root, status, 2);
        return root;
    }

    private async Task RefreshAsync()
    {
        if (busy) return;
        string? serial = (devices.SelectedItem as Device)?.Serial;
        int? profile = (users.SelectedItem as DeviceUser)?.Id;
        string? package = currentApp?.Package;
        string? permission = CurrentPermission?.Id;
        await RunAsync("正在检测设备…", async () =>
        {
            var list = await client.DiscoverAsync(lifetime.Token);
            var next = list.FirstOrDefault(item => item.Serial == serial)
                ?? list.FirstOrDefault(item => item.State == "device") ?? list.FirstOrDefault();
            rebuilding = true;
            devices.ItemsSource = list;
            devices.SelectedItem = next;
            rebuilding = false;
            await LoadDeviceAsync(next, next?.Serial == serial ? profile : null,
                next?.Serial == serial ? package : null, permission);
        });
    }

    private async Task LoadDeviceAsync(Device? next, int? profile = null, string? package = null, string? permission = null)
    {
        device = null;
        rebuilding = true;
        users.ItemsSource = null;
        rebuilding = false;
        allApps = [];
        RenderApps();
        ClearApp();
        if (next?.State != "device")
        {
            status.Text = next?.State switch
            {
                "unauthorized" => "请在手机上允许 USB 调试，然后点击刷新。",
                null => "未检测到手机。用 USB 数据线连接手机，开启 USB 调试，然后点击刷新。",
                _ => $"设备处于「{next.StateText}」状态，恢复连接后点击刷新。"
            };
            return;
        }

        var info = await client.DescribeAsync(next, lifetime.Token);
        device = next;
        api = info.Api;
        definitions = info.Definitions;
        DeviceUser selected = info.Users.FirstOrDefault(value => value.Id == profile)
            ?? info.Users.First(value => value.Id == info.Current);
        rebuilding = true;
        users.ItemsSource = info.Users;
        users.SelectedItem = selected;
        rebuilding = false;
        await LoadAppsAsync(next, selected.Id, package, permission);
    }

    private async Task LoadAppsAsync(Device connected, int profile, string? package = null, string? permission = null)
    {
        user = profile;
        allApps = [];
        RenderApps();
        ClearApp();
        status.Text = "正在读取已安装应用…";
        allApps = await client.AppsAsync(connected, profile, lifetime.Token);
        RenderApps(package);
        if (CurrentSelection is { } app) await LoadPermissionsAsync(app, permission);
        else status.Text = $"已连接 · {allApps.Count} 个应用";
    }

    private async Task LoadPermissionsAsync(InstalledApp app, string? permission = null)
    {
        if (device is not { } connected) return;
        currentApp = app;
        title.Text = app.Label;
        subtitle.Text = app.Package;
        allPermissions = [];
        RenderPermissions();
        var result = await client.PermissionsAsync(connected, user, api, app, definitions, lifetime.Token);
        allPermissions = result.Items;
        subtitle.Text = string.Join("   ·   ", new[]
        {
            app.Package, result.Version.Length == 0 ? "" : $"版本 {result.Version}",
            result.TargetSdk == 0 ? "" : $"目标 SDK {result.TargetSdk}"
        }.Where(value => value.Length > 0));
        RenderPermissions(permission);
        status.Text = allPermissions.Count == 0 ? "此应用没有可显示的权限。" :
            $"{app.Label} · {allPermissions.Count} 项权限和特殊访问";
    }

    private async Task ChangeAsync(bool allow)
    {
        if (device is not { } connected || currentApp is not { } app ||
            CurrentPermission is not { CanChange: true } permission) return;
        if (!allow)
        {
            var confirm = new ContentDialog
            {
                XamlRoot = root.XamlRoot, Title = "撤销权限",
                Content = $"撤销「{app.Label}」的「{permission.Label}」权限？Android 可能会停止该应用。",
                PrimaryButtonText = "撤销", CloseButtonText = "取消", DefaultButton = ContentDialogButton.Close
            };
            if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
        }

        await RunAsync(allow ? "正在授予权限…" : "正在撤销权限…", async () =>
        {
            string? failure = null;
            try { await client.ChangeAsync(connected, user, app, permission, allow, lifetime.Token); }
            catch (AndroidException error) { failure = error.Message; }
            await LoadPermissionsAsync(app, permission.Id);
            var actual = allPermissions.FirstOrDefault(value => value.Id == permission.Id);
            if (failure is not null) throw new AndroidException($"Android 返回错误。当前状态为「{actual?.State ?? "无法确认"}」。\n\n{failure}");
            if (actual?.Granted != allow) throw new AndroidException($"系统状态未达到预期。当前状态为「{actual?.State ?? "无法确认"}」。");
            status.Text = $"{permission.Label} · {actual.State}";
        });
    }

    private async Task OpenSettingsAsync()
    {
        if (device is not { } connected || currentApp is not { } app) return;
        var selected = CurrentPermission?.Special;
        await RunAsync("正在打开手机设置…", async () =>
        {
            await client.OpenSettingsAsync(connected, user, app, selected, lifetime.Token);
            status.Text = "已打开手机设置。修改后按 F5 或点击「刷新」。";
        });
    }

    private void RenderApps(string? select = null)
    {
        if (closed) return;
        select ??= CurrentSelection?.Package;
        string term = search.Text.Trim();
        var items = allApps.Where(app => (system.IsOn || !app.IsSystem) &&
            app.SearchText.Contains(term, StringComparison.CurrentCultureIgnoreCase)).ToArray();
        rebuilding = true;
        apps.Items.Clear();
        foreach (var app in items)
        {
            var labels = new StackPanel { Spacing = 3, Margin = new Thickness(0, 5, 0, 5) };
            labels.Children.Add(Text(app.Label, 14));
            var id = Text(app.Package, 11);
            id.Opacity = .64;
            labels.Children.Add(id);
            var item = new ListViewItem { Content = labels, Tag = app, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(item, app.Label);
            apps.Items.Add(item);
            if (select == app.Package) apps.SelectedItem = item;
        }
        rebuilding = false;
        count.Text = $"{items.Length} 个应用";
        if (!busy && CurrentSelection is null && currentApp is not null) ClearApp();
    }

    private void RenderPermissions(string? select = null)
    {
        if (closed) return;
        select ??= CurrentPermission?.Id;
        string term = filter.Text.Trim();
        var entries = allPermissions.Where(item =>
            (kinds.SelectedIndex switch
            {
                1 => item.CanChange,
                2 => item.Special is not null,
                3 => !item.CanChange && item.Special is null,
                _ => true
            }) && (item.Label.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
                item.Id.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(item => item.CanChange ? 0 : item.Special is not null ? 1 : 2)
            .ThenBy(item => item.Label, StringComparer.CurrentCultureIgnoreCase);
        permissions.Items.Clear();
        foreach (var entry in entries)
        {
            var layout = PermissionGrid();
            layout.Children.Add(Text(entry.Label, 13));
            var kind = Text(entry.Kind, 12);
            kind.Opacity = .72;
            Place(layout, kind, 0, 1);
            var state = Text(entry.State, 12);
            state.Opacity = entry.Granted is true ? 1 : .72;
            state.FontWeight = entry.Granted is true ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
            Place(layout, state, 0, 2);
            var item = new ListViewItem { Content = layout, Tag = entry, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(item, $"{entry.Label}，{entry.Kind}，{entry.State}");
            ToolTipService.SetToolTip(item, entry.Special is null ? entry.Id : entry.Description);
            permissions.Items.Add(item);
            if (select == entry.Id) permissions.SelectedItem = item;
        }
        if (permissions.SelectedItem is { } selected) permissions.ScrollIntoView(selected);
        UpdateDetails();
    }

    private void ClearApp()
    {
        currentApp = null;
        allPermissions = [];
        title.Text = "选择一个应用";
        subtitle.Text = "从左侧搜索和选择应用。";
        RenderPermissions();
    }

    private void UpdateDetails()
    {
        var entry = CurrentPermission;
        detailsTitle.Text = entry?.Label ?? "权限详情";
        details.Text = entry is null ? "" : entry.Special is not null ? entry.Description :
            entry.Id + (entry.Description.Length == 0 ? "" : Environment.NewLine + entry.Description);
        UpdateButtons();
    }

    private async Task RunAsync(string message, Func<Task> action)
    {
        if (busy || closed) return;
        busy = true;
        status.Text = message;
        UpdateButtons();
        try { await action(); }
        catch (OperationCanceledException) when (closed) { }
        catch (Exception error)
        {
            if (closed) return;
            status.Text = "操作未完成";
            await new ContentDialog
            {
                XamlRoot = root.XamlRoot, Title = "操作未完成",
                Content = error.Message, CloseButtonText = "关闭"
            }.ShowAsync();
        }
        finally
        {
            busy = false;
            if (!closed) UpdateButtons();
        }
    }

    private void UpdateButtons()
    {
        bool ready = !busy && device is not null;
        refresh.IsEnabled = !busy;
        progress.IsActive = busy;
        progress.Opacity = busy ? 1 : 0;
        devices.IsEnabled = !busy && devices.Items.Count > 0;
        users.IsEnabled = ready && users.Items.Count > 1;
        search.IsEnabled = apps.IsEnabled = system.IsEnabled = ready;
        permissions.IsEnabled = kinds.IsEnabled = filter.IsEnabled = ready && currentApp is not null;
        var entry = CurrentPermission;
        grant.IsEnabled = ready && entry is { CanChange: true, Granted: not true };
        revoke.IsEnabled = ready && entry is { CanChange: true, Granted: true };
        settings.IsEnabled = ready && currentApp is not null;
        settings.Content = entry?.Special is not null ? "打开设置" : "应用信息";
    }

    private InstalledApp? CurrentSelection => (apps.SelectedItem as ListViewItem)?.Tag as InstalledApp;
    private PermissionEntry? CurrentPermission => (permissions.SelectedItem as ListViewItem)?.Tag as PermissionEntry;

    private static Grid PermissionGrid()
    {
        var grid = new Grid { ColumnSpacing = 9 };
        Columns(grid, new GridLength(1, GridUnitType.Star), new GridLength(109), new GridLength(145));
        return grid;
    }

    private static Border Card(UIElement child) => new()
    {
        Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
        BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Child = child
    };

    private static TextBlock Text(string value, double size) => new()
    {
        Text = value, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static SolidColorBrush Brush(uint color) => new(Windows.UI.Color.FromArgb(255,
        (byte)(color >> 16), (byte)(color >> 8), (byte)color));

    private static ComboBox Picker(string name, double width)
    {
        var box = new ComboBox { Width = width, PlaceholderText = name };
        AutomationProperties.SetName(box, name);
        return box;
    }

    private static void Rows(Grid grid, params GridLength[] heights)
    {
        foreach (var height in heights) grid.RowDefinitions.Add(new RowDefinition { Height = height });
    }

    private static void Columns(Grid grid, params GridLength[] widths)
    {
        foreach (var width in widths) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
    }

    private static void Place(Grid grid, FrameworkElement child, int row, int column = 0)
    {
        Grid.SetRow(child, row);
        Grid.SetColumn(child, column);
        grid.Children.Add(child);
    }
}
