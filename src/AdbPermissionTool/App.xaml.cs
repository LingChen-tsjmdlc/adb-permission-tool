using Microsoft.UI.Xaml;

namespace AdbPermissionTool;

public partial class App : Application
{
    private MainWindow? window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        window = new MainWindow(new AndroidClient());
        window.Activate();
    }
}
