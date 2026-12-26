namespace FolderSandbox.Core.Models;

public enum AppTheme
{
    Light,
    Dark
}

public enum AppLanguage
{
    En,
    Ru
}

public sealed class AppConfig
{
    public string SandboxStorageRoot { get; set; } = DefaultSandboxStorageRoot();
    public int CleanupDays { get; set; } = 14;
    public long MinFreeSpaceMb { get; set; } = 1024;
    public List<string> DefaultExcludes { get; set; } = new()
    {
        ".git",
        "node_modules",
        "__pycache__",
        "*.tmp"
    };

    /// <summary>UI theme: Light or Dark.</summary>
    public string Theme { get; set; } = "Light";

    /// <summary>UI language: en or ru.</summary>
    public string Language { get; set; } = "en";

    /// <summary>Check GitHub releases for updates on startup.</summary>
    public bool CheckUpdatesOnStartup { get; set; } = true;

    public static string DefaultSandboxStorageRoot()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(local, "FolderSandbox", "sandboxes");
    }

    public static string ConfigDirectory()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "FolderSandbox");
    }

    public static string ConfigPath() => Path.Combine(ConfigDirectory(), "config.json");
    public static string PresetsPath() => Path.Combine(ConfigDirectory(), "presets.json");
    public static string LogsDirectory()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(local, "FolderSandbox", "logs");
    }

    public AppTheme GetTheme()
        => string.Equals(Theme, "Dark", StringComparison.OrdinalIgnoreCase) ? AppTheme.Dark : AppTheme.Light;

    public AppLanguage GetLanguage()
        => string.Equals(Language, "ru", StringComparison.OrdinalIgnoreCase) ? AppLanguage.Ru : AppLanguage.En;

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(SandboxStorageRoot))
            SandboxStorageRoot = DefaultSandboxStorageRoot();
        DefaultExcludes ??= new List<string> { ".git", "node_modules", "__pycache__", "*.tmp" };
        Theme = GetTheme() == AppTheme.Dark ? "Dark" : "Light";
        Language = GetLanguage() == AppLanguage.Ru ? "ru" : "en";
        if (CleanupDays < 0) CleanupDays = 14;
        if (MinFreeSpaceMb < 0) MinFreeSpaceMb = 1024;
    }
}

public sealed class Preset
{
    public string Name { get; set; } = string.Empty;
    public string? Command { get; set; }
    public CopyMode Mode { get; set; } = CopyMode.Fast;
    public List<string> Excludes { get; set; } = new();
    public string AfterRun { get; set; } = "diff"; // diff | report
}

public sealed class PresetStore
{
    public List<Preset> Presets { get; set; } = new();
}
