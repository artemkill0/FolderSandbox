using System.Windows;
using FolderSandbox.Gui.ViewModels;

namespace FolderSandbox.Gui;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }
}
