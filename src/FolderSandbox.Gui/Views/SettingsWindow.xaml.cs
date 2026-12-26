using System.Windows;
using FolderSandbox.Core.Models;
using FolderSandbox.Gui.Services;
using FolderSandbox.Gui.ViewModels;

namespace FolderSandbox.Gui.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        LoadOptions();
    }

    private void LoadOptions()
    {
        var themeOptions = new[]
        {
            new OptionItem("Light", UiSettingsManager.L("Settings.Theme.Light", "Light")),
            new OptionItem("Dark", UiSettingsManager.L("Settings.Theme.Dark", "Dark")),
        };
        ThemeCombo.ItemsSource = themeOptions;
        ThemeCombo.SelectedValue = App.CurrentConfig.GetTheme() == AppTheme.Dark ? "Dark" : "Light";

        var languageOptions = new[]
        {
            new OptionItem("en", UiSettingsManager.L("Settings.Language.En", "English")),
            new OptionItem("ru", UiSettingsManager.L("Settings.Language.Ru", "Русский")),
        };
        LanguageCombo.ItemsSource = languageOptions;
        LanguageCombo.SelectedValue = App.CurrentConfig.GetLanguage() == AppLanguage.Ru ? "ru" : "en";

        UpdatesCheckBox.IsChecked = App.CurrentConfig.CheckUpdatesOnStartup;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var theme = (ThemeCombo.SelectedValue as string) ?? "Light";
        var language = (LanguageCombo.SelectedValue as string) ?? "en";

        App.CurrentConfig.Theme = theme;
        App.CurrentConfig.Language = language;
        App.CurrentConfig.CheckUpdatesOnStartup = UpdatesCheckBox.IsChecked == true;
        App.CurrentConfig.Normalize();

        UiSettingsManager.Apply(App.CurrentConfig);
        App.SaveCurrentConfig();

        if (Owner?.DataContext is MainViewModel vm)
            vm.RefreshLocalizedTexts();

        DialogResult = true;
        Close();
    }

    private sealed record OptionItem(string Value, string Label);
}
