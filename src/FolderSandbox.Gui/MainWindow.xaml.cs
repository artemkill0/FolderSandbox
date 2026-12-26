using System.Windows;
using FolderSandbox.Gui.ViewModels;
using FolderSandbox.Gui.Views;

namespace FolderSandbox.Gui;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsWindow
        {
            Owner = this
        };
        dlg.ShowDialog();
    }
}
