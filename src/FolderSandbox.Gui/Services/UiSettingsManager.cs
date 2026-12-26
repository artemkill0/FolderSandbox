using System.Windows;
using FolderSandbox.Core.Models;

namespace FolderSandbox.Gui.Services;

public static class UiSettingsManager
{
    private const string ThemePrefix = "Themes/";
    private const string StringsPrefix = "Localization/Strings.";

    public static AppTheme CurrentTheme { get; private set; } = AppTheme.Light;
    public static AppLanguage CurrentLanguage { get; private set; } = AppLanguage.En;

    public static void Apply(AppConfig config)
    {
        ApplyTheme(config.GetTheme());
        ApplyLanguage(config.GetLanguage());
    }

    public static void ApplyTheme(AppTheme theme)
    {
        CurrentTheme = theme;
        var uri = theme == AppTheme.Dark
            ? new Uri("Themes/DarkTheme.xaml", UriKind.Relative)
            : new Uri("Themes/LightTheme.xaml", UriKind.Relative);
        ReplaceDictionary(ThemePrefix, uri);
    }

    public static void ApplyLanguage(AppLanguage language)
    {
        CurrentLanguage = language;
        var uri = language == AppLanguage.Ru
            ? new Uri("Localization/Strings.ru.xaml", UriKind.Relative)
            : new Uri("Localization/Strings.en.xaml", UriKind.Relative);
        ReplaceDictionary(StringsPrefix, uri);
    }

    public static string L(string key, string? fallback = null)
    {
        if (Application.Current?.TryFindResource(key) is string s)
            return s;
        return fallback ?? key;
    }

    public static string Lf(string key, params object[] args)
    {
        var fmt = L(key);
        try { return string.Format(fmt, args); }
        catch { return fmt; }
    }

    private static void ReplaceDictionary(string pathPrefix, Uri newUri)
    {
        var app = Application.Current;
        if (app == null) return;

        var merged = app.Resources.MergedDictionaries;
        ResourceDictionary? existing = null;
        for (int i = merged.Count - 1; i >= 0; i--)
        {
            var md = merged[i];
            if (md.Source != null && md.Source.OriginalString.Contains(pathPrefix, StringComparison.OrdinalIgnoreCase))
            {
                existing = md;
                merged.RemoveAt(i);
            }
        }

        merged.Add(new ResourceDictionary { Source = newUri });
    }
}
