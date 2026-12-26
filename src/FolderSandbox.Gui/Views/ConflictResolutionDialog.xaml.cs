using System.Windows;
using FolderSandbox.Core.Models;

namespace FolderSandbox.Gui.Views;

public partial class ConflictResolutionDialog : Window
{
    public ConflictResolutionDialog(ConflictResolution defaultResolution, string message)
    {
        InitializeComponent();
        MessageText.Text = message;
        ResolutionBox.ItemsSource = Enum.GetValues<ConflictResolution>();
        ResolutionBox.SelectedItem = defaultResolution;
    }

    public ConflictResolution SelectedResolution =>
        ResolutionBox.SelectedItem is ConflictResolution r ? r : ConflictResolution.KeepBoth;

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}

