using System.Windows;
using McOfflineLauncher.Services;
using McOfflineLauncher.Views;

namespace McOfflineLauncher;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var options = StartupOptions.Parse(e.Args);
        var mainWindow = new MainWindow(options);
        MainWindow = mainWindow;
        mainWindow.Show();
    }
}
