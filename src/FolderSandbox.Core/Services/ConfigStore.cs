using FolderSandbox.Core.Models;

namespace FolderSandbox.Core.Services;

public static class ConfigStore
{
    public static AppConfig LoadConfig()
    {
        try
        {
            var cfg = JsonUtil.Load<AppConfig>(AppConfig.ConfigPath());
            if (cfg == null) return new AppConfig();
            cfg.Normalize();
            return cfg;
        }
        catch
        {
            return new AppConfig();
        }
    }

    public static void SaveConfig(AppConfig config)
    {
        config.Normalize();
        JsonUtil.Save(AppConfig.ConfigPath(), config);
    }

    public static PresetStore LoadPresets()
    {
        try
        {
            var store = JsonUtil.Load<PresetStore>(AppConfig.PresetsPath());
            if (store == null) return new PresetStore();
            store.Presets ??= new List<Preset>();
            return store;
        }
        catch
        {
            return new PresetStore();
        }
    }

    public static void SavePresets(PresetStore store)
    {
        JsonUtil.Save(AppConfig.PresetsPath(), store);
    }

    public static Preset? FindPreset(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var store = LoadPresets();
        return store.Presets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}
