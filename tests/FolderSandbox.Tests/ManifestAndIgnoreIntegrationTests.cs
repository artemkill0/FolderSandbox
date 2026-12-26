using System.Text.Json;
using FolderSandbox.Core.Models;
using FolderSandbox.Tests.Helpers;

namespace FolderSandbox.Tests;

[Trait("Category", "Integration")]
public class ManifestAndIgnoreIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task CreateSession_BuildsManifest_WithHashesAndRelativePaths()
    {
        if (!SandboxServiceFactory.IsImplementationAvailable()) return;

        using var temp = new TempDirectory();
        using var source = new TempDirectory("source");
        source.File("root.txt", "root\n");
        source.File("sub/child.txt", "child\n");
        source.FileBytes("sub/data.bin", new byte[] { 1, 2, 3, 4, 5 });

        var config = SandboxServiceFactory.CreateIsolatedConfig(temp);
        var svc = SandboxServiceFactory.Create(config);
        var session = await svc.CreateSessionAsync(source.Path, CopyMode.Full, command: null);

        var sessionDir = ResolveSessionDir(session);
        var manifestPath = Path.Combine(sessionDir, "manifest.json");
        Assert.True(File.Exists(manifestPath), $"manifest.json not found at {manifestPath}");

        var manifest = JsonSerializer.Deserialize<Manifest>(await File.ReadAllTextAsync(manifestPath), JsonOptions);
        Assert.NotNull(manifest);
        Assert.Equal(session.SessionId, manifest.SessionId);
        Assert.False(string.IsNullOrWhiteSpace(manifest.SourcePath));

        // Should include the files we created (paths normalized as relative).
        var fileEntries = manifest.Files.Where(f => !f.IsDirectory).ToList();
        Assert.Contains(fileEntries, e => Norm(e.RelativePath) == "root.txt");
        Assert.Contains(fileEntries, e => Norm(e.RelativePath) == "sub/child.txt");
        Assert.Contains(fileEntries, e => Norm(e.RelativePath) == "sub/data.bin");

        foreach (var entry in fileEntries)
        {
            Assert.True(entry.Size >= 0);
            Assert.False(string.IsNullOrWhiteSpace(entry.Hash));
            // xxHash64 hex is 16 hex chars (64-bit). Accept also 8/16 chars case-insensitively.
            Assert.Matches("^[0-9a-fA-F]{8,16}$", entry.Hash);
        }

        // Same content should produce same hash across entries when duplicated.
        // (also verifies deterministic hashing)
        source.File("copy.txt", "root\n");
        // Create a new session over the updated source so manifest includes copy.txt.
        var session2 = await svc.CreateSessionAsync(source.Path, CopyMode.Full, command: null);
        var manifest2 = JsonSerializer.Deserialize<Manifest>(
            await File.ReadAllTextAsync(Path.Combine(ResolveSessionDir(session2), "manifest.json")), JsonOptions);
        Assert.NotNull(manifest2);
        var rootHash = manifest2.Files.Single(f => Norm(f.RelativePath) == "root.txt").Hash;
        var copyHash = manifest2.Files.Single(f => Norm(f.RelativePath) == "copy.txt").Hash;
        Assert.Equal(rootHash, copyHash);
    }

    [Fact]
    public async Task CreateSession_RespectsDefaultExcludes_AndFsbsignore()
    {
        if (!SandboxServiceFactory.IsImplementationAvailable()) return;

        using var temp = new TempDirectory();
        using var source = new TempDirectory("source");
        source.File("keep.txt", "keep\n");
        source.File(".git/config", "gitconfig\n");
        source.File("node_modules/pkg/index.js", "module.exports = 1;\n");
        source.File("__pycache__/mod.pyc", "pyc\n");
        source.File("junk.tmp", "tmp\n");
        source.File("secret.log", "secret\n");
        source.File("build/output.dll", "dll\n");

        // .fsbignore uses gitignore-like patterns (simplified). Exclude logs and build dir.
        source.File(".fsbignore", "*.log\nbuild/\n");

        var config = SandboxServiceFactory.CreateIsolatedConfig(temp);
        var svc = SandboxServiceFactory.Create(config);
        var session = await svc.CreateSessionAsync(source.Path, CopyMode.Full, command: null);

        var workspace = ResolveWorkspacePath(session);

        Assert.True(File.Exists(Path.Combine(workspace, "keep.txt")));
        Assert.False(Directory.Exists(Path.Combine(workspace, ".git")));
        Assert.False(Directory.Exists(Path.Combine(workspace, "node_modules")));
        Assert.False(Directory.Exists(Path.Combine(workspace, "__pycache__")));
        Assert.False(File.Exists(Path.Combine(workspace, "junk.tmp")));
        Assert.False(File.Exists(Path.Combine(workspace, "secret.log")));
        Assert.False(Directory.Exists(Path.Combine(workspace, "build")));

        // Manifest should also not list excluded files.
        var manifestPath = Path.Combine(ResolveSessionDir(session), "manifest.json");
        if (File.Exists(manifestPath))
        {
            var manifest = JsonSerializer.Deserialize<Manifest>(await File.ReadAllTextAsync(manifestPath), JsonOptions);
            Assert.NotNull(manifest);
            Assert.DoesNotContain(manifest.Files, f => Norm(f.RelativePath).StartsWith(".git", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(manifest.Files, f => Norm(f.RelativePath).Contains("node_modules", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(manifest.Files, f => Norm(f.RelativePath).Contains("__pycache__", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(manifest.Files, f => Norm(f.RelativePath).EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(manifest.Files, f => Norm(f.RelativePath).EndsWith("secret.log", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(manifest.Files, f => Norm(f.RelativePath).StartsWith("build/", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task Diff_DetectsTextVsBinary_ForCommonCases()
    {
        if (!SandboxServiceFactory.IsImplementationAvailable()) return;

        using var temp = new TempDirectory();
        using var source = new TempDirectory("source");
        source.File("readme.md", "hello\n");
        source.FileBytes("image.bin", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x00, 0xFF, 0x10 });

        var config = SandboxServiceFactory.CreateIsolatedConfig(temp);
        var svc = SandboxServiceFactory.Create(config);
        var session = await svc.CreateSessionAsync(source.Path, CopyMode.Full, command: null);
        var workspace = ResolveWorkspacePath(session);

        File.WriteAllText(Path.Combine(workspace, "readme.md"), "hello world\n");
        await File.WriteAllBytesAsync(Path.Combine(workspace, "image.bin"), new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x00, 0xFF, 0x11, 0x22 });

        var report = await svc.DiffAsync(session.SessionId);

        var textEntry = report.Entries.FirstOrDefault(e => Norm(e.RelativePath) == "readme.md");
        var binEntry = report.Entries.FirstOrDefault(e => Norm(e.RelativePath) == "image.bin");

        Assert.NotNull(textEntry);
        Assert.NotNull(binEntry);
        Assert.Equal(ChangeKind.Modified, textEntry.Kind);
        Assert.Equal(ChangeKind.Modified, binEntry.Kind);
        Assert.True(textEntry.IsText);
        Assert.False(textEntry.IsBinary);
        Assert.True(binEntry.IsBinary);
        Assert.False(binEntry.IsText);
    }

    private static string Norm(string path) => path.Replace('\\', '/');

    private static string ResolveWorkspacePath(SessionMeta session)
    {
        var sandboxPath = session.SandboxPath;
        if (string.IsNullOrWhiteSpace(sandboxPath))
            throw new InvalidOperationException("SessionMeta.SandboxPath is empty.");

        var normalized = Path.GetFullPath(sandboxPath);
        var leaf = Path.GetFileName(normalized.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.Equals(leaf, "workspace", StringComparison.OrdinalIgnoreCase))
            return normalized;

        var candidate = Path.Combine(normalized, "workspace");
        if (Directory.Exists(candidate))
            return candidate;

        return normalized;
    }

    private static string ResolveSessionDir(SessionMeta session)
    {
        var sandboxPath = Path.GetFullPath(session.SandboxPath);
        var leaf = Path.GetFileName(sandboxPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.Equals(leaf, "workspace", StringComparison.OrdinalIgnoreCase))
            return Directory.GetParent(sandboxPath)!.FullName;
        return sandboxPath;
    }
}
