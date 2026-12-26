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

        try
        {
            CurrentConfig = ConfigStore.LoadConfig();
        }
        catch
        {
            CurrentConfig = new AppConfig();
        }

        try
        {
            UiSettingsManager.Apply(CurrentConfig);
        }
        catch (Exception ex)
        {
            // Fallback to defaults so the app still starts.
            try
            {
                CurrentConfig.Theme = "Light";
                CurrentConfig.Language = "en";
                UiSettingsManager.Apply(CurrentConfig);
            }
            catch
            {
                // ignore - built-in App.xaml defaults remain
            }
            MessageBox.Show(
                "Settings could not be applied. Defaults were used.\n\n" + ex.Message,
                "FolderSandbox",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    public static void SaveCurrentConfig()
    {
        ConfigStore.SaveConfig(CurrentConfig);
    }
}
