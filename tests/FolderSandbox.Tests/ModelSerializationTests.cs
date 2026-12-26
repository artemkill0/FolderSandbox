using System.Text.Json;
using FolderSandbox.Core.Models;

namespace FolderSandbox.Tests;

public class ModelSerializationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    [Fact]
    public void SessionMeta_RoundTrips_Json()
    {
        var meta = new SessionMeta
        {
            SessionId = "abc123",
            SourcePath = @"C:\Users\user\OneDrive\Мой проект",
            SandboxPath = @"C:\Users\user\AppData\Local\FolderSandbox\sandboxes\abc123\workspace",
            CreatedAt = new DateTimeOffset(2026, 4, 10, 12, 0, 0, TimeSpan.Zero),
            FinishedAt = new DateTimeOffset(2026, 4, 10, 12, 5, 0, TimeSpan.Zero),
            Mode = CopyMode.Fast,
            Command = "dotnet test",
            ExitCode = 0,
            Status = SessionStatus.Ran,
            ChangeCount = 3,
            ConflictCount = 1
        };

        var json = JsonSerializer.Serialize(meta, JsonOptions);
        var back = JsonSerializer.Deserialize<SessionMeta>(json, JsonOptions);

        Assert.NotNull(back);
        Assert.Equal(meta.SessionId, back.SessionId);
        Assert.Equal(meta.SourcePath, back.SourcePath);
        Assert.Equal(meta.SandboxPath, back.SandboxPath);
        Assert.Equal(meta.Mode, back.Mode);
        Assert.Equal(meta.Status, back.Status);
        Assert.Equal(meta.Command, back.Command);
        Assert.Equal(meta.ExitCode, back.ExitCode);
        Assert.Equal(meta.ChangeCount, back.ChangeCount);
        Assert.Equal(meta.ConflictCount, back.ConflictCount);
        Assert.Equal(meta.CreatedAt, back.CreatedAt);
        Assert.Equal(meta.FinishedAt, back.FinishedAt);
    }

    [Fact]
    public void Manifest_RoundTrips_Json_WithUnicodePaths()
    {
        var manifest = new Manifest
        {
            SessionId = "s1",
            SourcePath = @"C:\Users\user\OneDrive\Проект número 1",
            CreatedAt = DateTimeOffset.UtcNow,
            Files = new List<ManifestEntry>
            {
                new()
                {
                    RelativePath = "папка/файл.txt",
                    Size = 12,
                    LastWriteTimeUtc = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
                    Hash = "0123456789abcdef",
                    IsDirectory = false
                },
                new()
                {
                    RelativePath = "empty dir",
                    Size = 0,
                    LastWriteTimeUtc = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
                    Hash = string.Empty,
                    IsDirectory = true
                }
            }
        };

        var json = JsonSerializer.Serialize(manifest, JsonOptions);
        var back = JsonSerializer.Deserialize<Manifest>(json, JsonOptions);

        Assert.NotNull(back);
        Assert.Equal(manifest.SourcePath, back.SourcePath);
        Assert.Equal(2, back.Files.Count);
        Assert.Equal("папка/файл.txt", back.Files[0].RelativePath);
        Assert.Equal("0123456789abcdef", back.Files[0].Hash);
        Assert.True(back.Files[1].IsDirectory);
    }

    [Fact]
    public void DiffReport_ComputedCounts_ReflectEntries()
    {
        var report = new DiffReport
        {
            SessionId = "s1",
            SourcePath = "src",
            SandboxPath = "dst",
            GeneratedAt = DateTimeOffset.UtcNow,
            Entries = new List<DiffEntry>
            {
                new() { RelativePath = "a.txt", Kind = ChangeKind.Added },
                new() { RelativePath = "b.txt", Kind = ChangeKind.Modified },
                new() { RelativePath = "c.txt", Kind = ChangeKind.Deleted },
                new() { RelativePath = "d.txt", Kind = ChangeKind.Renamed },
                new() { RelativePath = "e.txt", Kind = ChangeKind.Added },
            }
        };

        Assert.Equal(2, report.Added);
        Assert.Equal(1, report.Modified);
        Assert.Equal(1, report.Deleted);
        Assert.Equal(1, report.Renamed);
    }

    [Fact]
    public void ApplyResult_HasConflicts_WhenConflictsPresent()
    {
        var result = new ApplyResult
        {
            SessionId = "s1",
            AppliedAt = DateTimeOffset.UtcNow,
            AppliedPaths = new List<string> { "a.txt" },
            Conflicts = new List<ConflictInfo>
            {
                new() { RelativePath = "b.txt", Reason = "source changed", ManifestHash = "aaa", SourceHashNow = "bbb" }
            }
        };

        Assert.True(result.HasConflicts);
        Assert.Single(result.Conflicts);
        Assert.Equal("b.txt", result.Conflicts[0].RelativePath);
    }

    [Fact]
    public void AppConfig_Defaults_AreStable()
    {
        var cfg = new AppConfig();

        Assert.Equal(14, cfg.CleanupDays);
        Assert.Equal(1024, cfg.MinFreeSpaceMb);
        Assert.Contains(".git", cfg.DefaultExcludes);
        Assert.Contains("node_modules", cfg.DefaultExcludes);
        Assert.Contains("__pycache__", cfg.DefaultExcludes);
        Assert.Contains("*.tmp", cfg.DefaultExcludes);
        Assert.EndsWith(System.IO.Path.Combine("FolderSandbox", "sandboxes"), cfg.SandboxStorageRoot);
    }

    [Fact]
    public void PresetStore_RoundTrips_Json()
    {
        var store = new PresetStore
        {
            Presets = new List<Preset>
            {
                new()
                {
                    Name = "python",
                    Command = "python main.py",
                    Mode = CopyMode.Full,
                    Excludes = new List<string> { ".venv", "*.pyc" },
                    AfterRun = "diff"
                }
            }
        };

        var json = JsonSerializer.Serialize(store, JsonOptions);
        var back = JsonSerializer.Deserialize<PresetStore>(json, JsonOptions);

        Assert.NotNull(back);
        var preset = Assert.Single(back.Presets);
        Assert.Equal("python", preset.Name);
        Assert.Equal("python main.py", preset.Command);
        Assert.Equal(CopyMode.Full, preset.Mode);
        Assert.Equal(new[] { ".venv", "*.pyc" }, preset.Excludes);
        Assert.Equal("diff", preset.AfterRun);
    }

    [Fact]
    public void AppConfig_Paths_MatchContract()
    {
        var configDir = AppConfig.ConfigDirectory();
        var configPath = AppConfig.ConfigPath();
        var presetsPath = AppConfig.PresetsPath();
        var logsDir = AppConfig.LogsDirectory();

        Assert.EndsWith(Path.Combine("FolderSandbox"), configDir);
        Assert.Equal(Path.Combine(configDir, "config.json"), configPath);
        Assert.Equal(Path.Combine(configDir, "presets.json"), presetsPath);
        Assert.EndsWith(Path.Combine("FolderSandbox", "logs"), logsDir);
    }
}
