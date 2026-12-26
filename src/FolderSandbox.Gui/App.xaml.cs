using System.Windows;
using FolderSandbox.Core.Models;
using FolderSandbox.Core.Services;
using FolderSandbox.Gui.Services;

namespace FolderSandbox.Gui;

public partial class App : Application
{
    public static AppConfig CurrentConfig { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        CurrentConfig = ConfigStore.LoadConfig();
        UiSettingsManager.Apply(CurrentConfig);

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    public static void SaveCurrentConfig()
    {
        ConfigStore.SaveConfig(CurrentConfig);
    }
}
