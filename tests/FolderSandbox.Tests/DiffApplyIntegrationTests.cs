using FolderSandbox.Core.Models;
using FolderSandbox.Core.Services;
using FolderSandbox.Tests.Helpers;

namespace FolderSandbox.Tests;

[Trait("Category", "Integration")]
public class DiffApplyIntegrationTests
{
    [Fact]
    public async Task SourceFolder_IsByteForByteUnchanged_AfterCreateAndWorkspaceEdits_BeforeApply()
    {
        if (!SandboxServiceFactory.IsImplementationAvailable()) return;

        using var temp = new TempDirectory();
        using var source = new TempDirectory("source");
        TestTree.CreateBasicSample(source);
        var before = TestTree.SnapshotFiles(source.Path);

        var config = SandboxServiceFactory.CreateIsolatedConfig(temp);
        var svc = SandboxServiceFactory.Create(config);

        var session = await svc.CreateSessionAsync(source.Path, CopyMode.Full, command: null);
        Assert.False(string.IsNullOrWhiteSpace(session.SessionId));
        Assert.Equal(SessionStatus.Created, session.Status);

        // Mutate the sandbox workspace (not the source).
        var workspace = ResolveWorkspacePath(session);
        Assert.True(Directory.Exists(workspace));
        File.WriteAllText(Path.Combine(workspace, "hello.txt"), "changed in sandbox\n");
        File.WriteAllText(Path.Combine(workspace, "new.txt"), "new\n");
        File.Delete(Path.Combine(workspace, "nested", "notes.md"));

        // No apply was called. Source must be identical.
        var after = TestTree.SnapshotFiles(source.Path);
        TestTree.AssertTreesEqual(before, after);
    }

    [Fact]
    public async Task Diff_ShowsAddedModifiedDeleted_OnTestFolder()
    {
        if (!SandboxServiceFactory.IsImplementationAvailable()) return;

        using var temp = new TempDirectory();
        using var source = new TempDirectory("source");
        source.File("keep.txt", "keep\n");
        source.File("modify.txt", "old\n");
        source.File("delete.txt", "bye\n");

        var config = SandboxServiceFactory.CreateIsolatedConfig(temp);
        var svc = SandboxServiceFactory.Create(config);
        var session = await svc.CreateSessionAsync(source.Path, CopyMode.Full, command: null);

        var workspace = ResolveWorkspacePath(session);
        File.WriteAllText(Path.Combine(workspace, "modify.txt"), "new content\n");
        File.WriteAllText(Path.Combine(workspace, "add.txt"), "added\n");
        File.Delete(Path.Combine(workspace, "delete.txt"));

        var report = await svc.DiffAsync(session.SessionId);

        Assert.Equal(session.SessionId, report.SessionId);
        Assert.Contains(report.Entries, e => e.RelativePath.Replace('\\', '/') == "add.txt" && e.Kind == ChangeKind.Added);
        Assert.Contains(report.Entries, e => e.RelativePath.Replace('\\', '/') == "modify.txt" && e.Kind == ChangeKind.Modified);
        Assert.Contains(report.Entries, e => e.RelativePath.Replace('\\', '/') == "delete.txt" && e.Kind == ChangeKind.Deleted);
        Assert.DoesNotContain(report.Entries, e => e.RelativePath.Replace('\\', '/') == "keep.txt");

        var added = report.Entries.Single(e => e.RelativePath.Replace('\\', '/') == "add.txt");
        Assert.Null(added.SizeBefore);
        Assert.NotNull(added.SizeAfter);

        var modified = report.Entries.Single(e => e.RelativePath.Replace('\\', '/') == "modify.txt");
        Assert.NotNull(modified.SizeBefore);
        Assert.NotNull(modified.SizeAfter);

        var deleted = report.Entries.Single(e => e.RelativePath.Replace('\\', '/') == "delete.txt");
        Assert.NotNull(deleted.SizeBefore);
        Assert.Null(deleted.SizeAfter);
    }

    [Fact]
    public async Task ApplyAll_TransfersChangesToSource()
    {
        if (!SandboxServiceFactory.IsImplementationAvailable()) return;

        using var temp = new TempDirectory();
        using var source = new TempDirectory("source");
        source.File("modify.txt", "old\n");
        source.File("delete.txt", "bye\n");

        var config = SandboxServiceFactory.CreateIsolatedConfig(temp);
        var svc = SandboxServiceFactory.Create(config);
        var session = await svc.CreateSessionAsync(source.Path, CopyMode.Full, command: null);
        var workspace = ResolveWorkspacePath(session);

        File.WriteAllText(Path.Combine(workspace, "modify.txt"), "new\n");
        File.WriteAllText(Path.Combine(workspace, "add.txt"), "added\n");
        File.Delete(Path.Combine(workspace, "delete.txt"));

        var result = await svc.ApplyAsync(session.SessionId, selectedPaths: null, defaultResolution: ConflictResolution.Overwrite);

        Assert.False(result.HasConflicts);
        Assert.Equal("new\n", File.ReadAllText(Path.Combine(source.Path, "modify.txt")));
        Assert.Equal("added\n", File.ReadAllText(Path.Combine(source.Path, "add.txt")));
        Assert.False(File.Exists(Path.Combine(source.Path, "delete.txt")));
        Assert.Contains(result.AppliedPaths.Select(Normalize), p => p == "modify.txt");
        Assert.Contains(result.AppliedPaths.Select(Normalize), p => p == "add.txt");
        Assert.Contains(result.AppliedPaths.Select(Normalize), p => p == "delete.txt");
    }

    [Fact]
    public async Task Discard_DeletesSandboxCopy_AndDoesNotTouchSource()
    {
        if (!SandboxServiceFactory.IsImplementationAvailable()) return;

        using var temp = new TempDirectory();
        using var source = new TempDirectory("source");
        TestTree.CreateBasicSample(source);
        var before = TestTree.SnapshotFiles(source.Path);

        var config = SandboxServiceFactory.CreateIsolatedConfig(temp);
        var svc = SandboxServiceFactory.Create(config);
        var session = await svc.CreateSessionAsync(source.Path, CopyMode.Full, command: null);
        var workspace = ResolveWorkspacePath(session);

        File.WriteAllText(Path.Combine(workspace, "hello.txt"), "mutated\n");
        File.WriteAllText(Path.Combine(workspace, "extra.txt"), "extra\n");

        await svc.DiscardAsync(session.SessionId);

        // Source untouched.
        var after = TestTree.SnapshotFiles(source.Path);
        TestTree.AssertTreesEqual(before, after);

        // Sandbox copy removed (workspace or session dir should no longer exist).
        var sessionDir = Path.GetDirectoryName(workspace);
        var sandboxGone = !Directory.Exists(workspace)
            || (sessionDir != null && !Directory.Exists(sessionDir));
        Assert.True(sandboxGone, $"Expected sandbox workspace to be removed after discard. workspace={workspace}");
    }

    [Fact]
    public async Task Apply_DetectsConflict_WhenSourceChangedBeforeApply_AndDoesNotLoseData()
    {
        if (!SandboxServiceFactory.IsImplementationAvailable()) return;

        using var temp = new TempDirectory();
        using var source = new TempDirectory("source");
        source.File("file.txt", "base\n");

        var config = SandboxServiceFactory.CreateIsolatedConfig(temp);
        var svc = SandboxServiceFactory.Create(config);
        var session = await svc.CreateSessionAsync(source.Path, CopyMode.Full, command: null);
        var workspace = ResolveWorkspacePath(session);

        // Change in sandbox.
        File.WriteAllText(Path.Combine(workspace, "file.txt"), "sandbox change\n");
        // Change in source AFTER session was created (simulates external edit).
        File.WriteAllText(Path.Combine(source.Path, "file.txt"), "source changed externally\n");

        var result = await svc.ApplyAsync(session.SessionId, selectedPaths: null, defaultResolution: ConflictResolution.Skip);

        Assert.True(result.HasConflicts);
        var conflict = Assert.Single(result.Conflicts, c => Normalize(c.RelativePath) == "file.txt");
        Assert.False(string.IsNullOrWhiteSpace(conflict.Reason));

        // No data loss: source must still contain its own newer content.
        Assert.Equal("source changed externally\n", File.ReadAllText(Path.Combine(source.Path, "file.txt")));

        // Sandbox workspace should still exist so the user can recover their change.
        Assert.True(File.Exists(Path.Combine(workspace, "file.txt")));
        Assert.Equal("sandbox change\n", File.ReadAllText(Path.Combine(workspace, "file.txt")));
    }

    [Fact]
    public async Task Apply_KeepBoth_PreservesBothVersions_WhenConflict()
    {
        if (!SandboxServiceFactory.IsImplementationAvailable()) return;

        using var temp = new TempDirectory();
        using var source = new TempDirectory("source");
        source.File("note.txt", "base\n");

        var config = SandboxServiceFactory.CreateIsolatedConfig(temp);
        var svc = SandboxServiceFactory.Create(config);
        var session = await svc.CreateSessionAsync(source.Path, CopyMode.Full, command: null);
        var workspace = ResolveWorkspacePath(session);

        File.WriteAllText(Path.Combine(workspace, "note.txt"), "sandbox\n");
        File.WriteAllText(Path.Combine(source.Path, "note.txt"), "source\n");

        var result = await svc.ApplyAsync(session.SessionId, selectedPaths: null, defaultResolution: ConflictResolution.KeepBoth);

        // The original source content must not be lost.
        Assert.Equal("source\n", File.ReadAllText(Path.Combine(source.Path, "note.txt")));

        // A conflict copy should exist (name contains "fsb-conflict" per contract).
        var conflictCopies = Directory.GetFiles(source.Path, "*fsb-conflict*", SearchOption.TopDirectoryOnly);
        Assert.NotEmpty(conflictCopies);
        Assert.Contains(conflictCopies, p => File.ReadAllText(p) == "sandbox\n");

        // Result should surface the conflict.
        Assert.True(result.HasConflicts || result.AppliedPaths.Any(p => Normalize(p).Contains("fsb-conflict", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task UnicodeAndSpacePaths_Work_EndToEnd()
    {
        if (!SandboxServiceFactory.IsImplementationAvailable()) return;

        using var temp = new TempDirectory();
        // Simulate OneDrive-like path with spaces and Unicode (no actual OneDrive required).
        using var source = new TempDirectory("OneDrive - Тест User Проект №1");
        var unicodeName = "папка с пробелами/файл номер 1.txt";
        source.File(unicodeName, "привет мир\n");

        var before = TestTree.SnapshotFiles(source.Path);
        var config = SandboxServiceFactory.CreateIsolatedConfig(temp);
        var svc = SandboxServiceFactory.Create(config);

        var session = await svc.CreateSessionAsync(source.Path, CopyMode.Full, command: null);
        var workspace = ResolveWorkspacePath(session);

        // Source unchanged after create.
        TestTree.AssertTreesEqual(before, TestTree.SnapshotFiles(source.Path));

        // Edit inside sandbox using unicode path.
        var sandboxFile = Path.Combine(workspace, "папка с пробелами", "файл номер 1.txt");
        Assert.True(File.Exists(sandboxFile));
        File.WriteAllText(sandboxFile, "обновлено\n");
        File.WriteAllText(Path.Combine(workspace, "папка с пробелами", "новый файл.txt"), "новый\n");

        var report = await svc.DiffAsync(session.SessionId);
        Assert.Contains(report.Entries, e => Normalize(e.RelativePath).EndsWith("файл номер 1.txt", StringComparison.OrdinalIgnoreCase) && e.Kind == ChangeKind.Modified);
        Assert.Contains(report.Entries, e => Normalize(e.RelativePath).EndsWith("новый файл.txt", StringComparison.OrdinalIgnoreCase) && e.Kind == ChangeKind.Added);

        var result = await svc.ApplyAsync(session.SessionId, null, ConflictResolution.Overwrite);
        Assert.False(result.HasConflicts);
        Assert.Equal("обновлено\n", File.ReadAllText(Path.Combine(source.Path, "папка с пробелами", "файл номер 1.txt")));
        Assert.Equal("новый\n", File.ReadAllText(Path.Combine(source.Path, "папка с пробелами", "новый файл.txt")));
    }

    [Fact]
    public async Task Apply_SelectedPaths_OnlyAppliesThoseChanges()
    {
        if (!SandboxServiceFactory.IsImplementationAvailable()) return;

        using var temp = new TempDirectory();
        using var source = new TempDirectory("source");
        source.File("a.txt", "a-old\n");
        source.File("b.txt", "b-old\n");

        var config = SandboxServiceFactory.CreateIsolatedConfig(temp);
        var svc = SandboxServiceFactory.Create(config);
        var session = await svc.CreateSessionAsync(source.Path, CopyMode.Full, command: null);
        var workspace = ResolveWorkspacePath(session);

        File.WriteAllText(Path.Combine(workspace, "a.txt"), "a-new\n");
        File.WriteAllText(Path.Combine(workspace, "b.txt"), "b-new\n");

        var result = await svc.ApplyAsync(session.SessionId, selectedPaths: new[] { "a.txt" }, defaultResolution: ConflictResolution.Overwrite);

        Assert.Equal("a-new\n", File.ReadAllText(Path.Combine(source.Path, "a.txt")));
        Assert.Equal("b-old\n", File.ReadAllText(Path.Combine(source.Path, "b.txt")));
        Assert.Contains(result.AppliedPaths.Select(Normalize), p => p == "a.txt");
        Assert.DoesNotContain(result.AppliedPaths.Select(Normalize), p => p == "b.txt");
    }

    private static string Normalize(string path) => path.Replace('\\', '/');

    private static string ResolveWorkspacePath(SessionMeta session)
    {
        var sandboxPath = session.SandboxPath;
        if (string.IsNullOrWhiteSpace(sandboxPath))
            throw new InvalidOperationException("SessionMeta.SandboxPath is empty.");

        // Contract: workspace lives under <session>/workspace.
        // Accept either SandboxPath being the workspace itself or the session root.
        var normalized = Path.GetFullPath(sandboxPath);
        var leaf = Path.GetFileName(normalized.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.Equals(leaf, "workspace", StringComparison.OrdinalIgnoreCase))
            return normalized;

        var candidate = Path.Combine(normalized, "workspace");
        if (Directory.Exists(candidate))
            return candidate;

        // Fallback: some implementations may point SandboxPath directly at the copy.
        return normalized;
    }
}
