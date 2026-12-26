using System.Text.Json;
using FolderSandbox.Core.Models;
using FolderSandbox.Core.Services;

namespace FolderSandbox.Tests;

public class ConfigSettingsTests
{
    [Fact]
    public void AppConfig_Defaults_IncludeThemeAndLanguage()
    {
        var cfg = new AppConfig();
        Assert.Equal("Light", cfg.Theme);
        Assert.Equal("en", cfg.Language);
        Assert.Equal(AppTheme.Light, cfg.GetTheme());
        Assert.Equal(AppLanguage.En, cfg.GetLanguage());
    }

    [Theory]
    [InlineData("Dark", AppTheme.Dark)]
    [InlineData("dark", AppTheme.Dark)]
    [InlineData("Light", AppTheme.Light)]
    [InlineData("unknown", AppTheme.Light)]
    [InlineData(null, AppTheme.Light)]
    [InlineData("", AppTheme.Light)]
    public void AppConfig_GetTheme_ParsesAndDefaults(string? value, AppTheme expected)
    {
        var cfg = new AppConfig { Theme = value! };
        Assert.Equal(expected, cfg.GetTheme());
    }

    [Theory]
    [InlineData("ru", AppLanguage.Ru)]
    [InlineData("RU", AppLanguage.Ru)]
    [InlineData("en", AppLanguage.En)]
    [InlineData("unknown", AppLanguage.En)]
    [InlineData(null, AppLanguage.En)]
    public void AppConfig_GetLanguage_ParsesAndDefaults(string? value, AppLanguage expected)
    {
        var cfg = new AppConfig { Language = value! };
        Assert.Equal(expected, cfg.GetLanguage());
    }

    [Fact]
    public void AppConfig_Normalize_StabilizesValues()
    {
        var cfg = new AppConfig
        {
            Theme = "DARK",
            Language = "RU",
            SandboxStorageRoot = " ",
            CleanupDays = -5,
            MinFreeSpaceMb = -1,
            DefaultExcludes = null!
        };

        cfg.Normalize();

        Assert.Equal("Dark", cfg.Theme);
        Assert.Equal("ru", cfg.Language);
        Assert.Equal(AppConfig.DefaultSandboxStorageRoot(), cfg.SandboxStorageRoot);
        Assert.Equal(14, cfg.CleanupDays);
        Assert.Equal(1024, cfg.MinFreeSpaceMb);
        Assert.NotNull(cfg.DefaultExcludes);
        Assert.Contains(".git", cfg.DefaultExcludes);
    }

    [Fact]
    public void AppConfig_RoundTrips_ThemeAndLanguage_Json()
    {
        var cfg = new AppConfig
        {
            Theme = "Dark",
            Language = "ru",
            CleanupDays = 7
        };

        var json = JsonSerializer.Serialize(cfg, JsonUtil.Options);
        var back = JsonSerializer.Deserialize<AppConfig>(json, JsonUtil.Options);

        Assert.NotNull(back);
        Assert.Equal("Dark", back.Theme);
        Assert.Equal("ru", back.Language);
        Assert.Equal(7, back.CleanupDays);
        Assert.Equal(AppTheme.Dark, back.GetTheme());
        Assert.Equal(AppLanguage.Ru, back.GetLanguage());
    }

    [Fact]
    public void ConfigStore_SaveLoad_RoundTrips_ThemeAndLanguage()
    {
        var dir = Path.Combine(Path.GetTempPath(), "FolderSandboxTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "config.json");
        try
        {
            var cfg = new AppConfig { Theme = "Dark", Language = "ru", CleanupDays = 3 };
            JsonUtil.Save(path, cfg);
            var loaded = JsonUtil.Load<AppConfig>(path);

            Assert.NotNull(loaded);
            loaded!.Normalize();
            Assert.Equal("Dark", loaded.Theme);
            Assert.Equal("ru", loaded.Language);
            Assert.Equal(3, loaded.CleanupDays);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }
}
