namespace FolderSandbox.Core.Models;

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
