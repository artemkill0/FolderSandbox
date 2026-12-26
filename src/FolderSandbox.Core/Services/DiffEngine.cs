using FolderSandbox.Core.Models;

namespace FolderSandbox.Core.Services;

internal static class DiffEngine
{
    public static DiffReport BuildDiff(SessionMeta session, Manifest manifest, IEnumerable<string> defaultExcludes)
    {
        var workspace = Path.Combine(session.SandboxPath, "workspace");
        if (!Directory.Exists(PathUtil.IOPath(workspace)))
            throw new DirectoryNotFoundException($"Workspace not found for session {session.SessionId}: {workspace}");

        var sourceRoot = session.SourcePath;
        var rules = IgnoreRules.Build(sourceRoot, defaultExcludes, loadFsbiIgnore: true);

        var workspaceFiles = ScanWorkspaceFiles(workspace, rules);
        var manifestFiles = manifest.Files.Where(f => !f.IsDirectory)
            .ToDictionary(f => NormalizeRel(f.RelativePath), StringComparer.OrdinalIgnoreCase);

        var report = new DiffReport
        {
            SessionId = session.SessionId,
            SourcePath = session.SourcePath,
            SandboxPath = session.SandboxPath,
            GeneratedAt = DateTimeOffset.UtcNow,
            Entries = new List<DiffEntry>()
        };

        // Added / Modified
        foreach (var wf in workspaceFiles.Values.OrderBy(f => f.RelativePath, StringComparer.Ordinal))
        {
            var fullWorkspacePath = Path.Combine(workspace, wf.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!manifestFiles.TryGetValue(NormalizeRel(wf.RelativePath), out var mf))
            {
                if (string.IsNullOrEmpty(wf.Hash))
                    wf.Hash = FileHasher.HashFile(fullWorkspacePath);

                var entry = new DiffEntry
                {
                    RelativePath = wf.RelativePath,
                    Kind = ChangeKind.Added,
                    SizeBefore = null,
                    SizeAfter = wf.Size,
                    ModifiedBeforeUtc = null,
                    ModifiedAfterUtc = wf.LastWriteTimeUtc,
                    HashBefore = null,
                    HashAfter = wf.Hash,
                };
                FillTextDiff(entry, null, fullWorkspacePath, isAdded: true, isDeleted: false);
                report.Entries.Add(entry);
            }
            else
            {
                // Compare size+mtime then hash when differ/uncertain
                bool sizeSame = wf.Size == mf.Size;
                bool mtimeSame = wf.LastWriteTimeUtc.ToUnixTimeSeconds() == mf.LastWriteTimeUtc.ToUnixTimeSeconds()
                    && wf.LastWriteTimeUtc.Ticks == mf.LastWriteTimeUtc.Ticks;
                // mtime can have different precision; compare ticks but also allow exact equality only.
                // If size+mtime same -> treat as unchanged. Otherwise hash.
                bool unchanged;
                if (sizeSame && mtimeSame)
                {
                    unchanged = true;
                    wf.Hash = mf.Hash; // no need to rehash
                }
                else
                {
                    // hash when size/mtime differ or uncertain
                    if (string.IsNullOrEmpty(wf.Hash))
                        wf.Hash = FileHasher.HashFile(fullWorkspacePath);
                    unchanged = string.Equals(wf.Hash, mf.Hash, StringComparison.OrdinalIgnoreCase);
                }

                if (!unchanged)
                {
                    var entry = new DiffEntry
                    {
                        RelativePath = wf.RelativePath,
                        Kind = ChangeKind.Modified,
                        SizeBefore = mf.Size,
                        SizeAfter = wf.Size,
                        ModifiedBeforeUtc = mf.LastWriteTimeUtc,
                        ModifiedAfterUtc = wf.LastWriteTimeUtc,
                        HashBefore = mf.Hash,
                        HashAfter = wf.Hash,
                    };

                    // Diff is workspace vs source baseline. Best effort: use current source file if it still matches manifest.
                    var sourceFile = Path.Combine(sourceRoot, wf.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                    FillTextDiff(entry, sourceFile, fullWorkspacePath, isAdded: false, isDeleted: false, manifestHashForSource: mf.Hash);
                    report.Entries.Add(entry);
                }
            }
        }

        // Deleted
        foreach (var mf in manifestFiles.Values.OrderBy(f => f.RelativePath, StringComparer.Ordinal))
        {
            if (!workspaceFiles.ContainsKey(NormalizeRel(mf.RelativePath)))
            {
                var entry = new DiffEntry
                {
                    RelativePath = mf.RelativePath,
                    Kind = ChangeKind.Deleted,
                    SizeBefore = mf.Size,
                    SizeAfter = null,
                    ModifiedBeforeUtc = mf.LastWriteTimeUtc,
                    ModifiedAfterUtc = null,
                    HashBefore = mf.Hash,
                    HashAfter = null,
                };
                var sourceFile = Path.Combine(sourceRoot, mf.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                FillTextDiff(entry, sourceFile, null, isAdded: false, isDeleted: true, manifestHashForSource: mf.Hash);
                report.Entries.Add(entry);
            }
        }

        // Sort for stable output
        report.Entries.Sort((a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));
        return report;
    }

    private static void FillTextDiff(DiffEntry entry, string? beforePath, string? afterPath, bool isAdded, bool isDeleted, string? manifestHashForSource = null)
    {
        // Determine binary/text.
        string? pathToProbe = afterPath ?? beforePath;
        if (pathToProbe == null || !File.Exists(PathUtil.IOPath(pathToProbe)))
        {
            entry.IsBinary = false;
            entry.IsText = false;
            entry.Note = "file missing for diff";
            return;
        }

        bool binary = TextFileUtil.IsProbablyBinary(pathToProbe);
        if (binary)
        {
            entry.IsBinary = true;
            entry.IsText = false;
            entry.Note = "binary file; metadata only";
            return;
        }

        entry.IsText = true;
        entry.IsBinary = false;

        string[] beforeLines = Array.Empty<string>();
        string[] afterLines = Array.Empty<string>();

        try
        {
            if (isDeleted)
            {
                // Prefer original source content if it still matches manifest; else just note.
                if (beforePath != null && File.Exists(PathUtil.IOPath(beforePath)))
                {
                    if (manifestHashForSource != null)
                    {
                        var srcHash = FileHasher.HashFile(beforePath);
                        if (string.Equals(srcHash, manifestHashForSource, StringComparison.OrdinalIgnoreCase))
                            beforeLines = TextFileUtil.ReadLinesSafe(beforePath);
                        else
                        {
                            // Source changed since session; can't reliably show original text. Use empty baseline marker.
                            entry.Note = "source changed since session; text diff shown against current source";
                            beforeLines = TextFileUtil.ReadLinesSafe(beforePath);
                        }
                    }
                    else
                    {
                        beforeLines = TextFileUtil.ReadLinesSafe(beforePath);
                    }
                }
            }
            else if (isAdded)
            {
                afterLines = afterPath != null && File.Exists(PathUtil.IOPath(afterPath)) ? TextFileUtil.ReadLinesSafe(afterPath) : Array.Empty<string>();
            }
            else
            {
                // modified
                if (beforePath != null && File.Exists(PathUtil.IOPath(beforePath)))
                {
                    if (manifestHashForSource != null)
                    {
                        var srcHash = FileHasher.HashFile(beforePath);
                        if (string.Equals(srcHash, manifestHashForSource, StringComparison.OrdinalIgnoreCase))
                        {
                            beforeLines = TextFileUtil.ReadLinesSafe(beforePath);
                        }
                        else
                        {
                            // Source changed since manifest. Still show diff vs current source but note it.
                            entry.Note = "source changed since session; diff is workspace vs current source";
                            beforeLines = TextFileUtil.ReadLinesSafe(beforePath);
                        }
                    }
                    else
                    {
                        beforeLines = TextFileUtil.ReadLinesSafe(beforePath);
                    }
                }
                afterLines = afterPath != null && File.Exists(PathUtil.IOPath(afterPath)) ? TextFileUtil.ReadLinesSafe(afterPath) : Array.Empty<string>();
            }

            entry.TextDiff = MyersDiff.UnifiedDiff(beforeLines, afterLines, $"a/{entry.RelativePath}", $"b/{entry.RelativePath}");
        }
        catch (Exception ex)
        {
            entry.Note = (entry.Note == null ? "" : entry.Note + "; ") + $"text diff unavailable: {ex.Message}";
        }
    }

    private static Dictionary<string, WorkspaceFileInfo> ScanWorkspaceFiles(string workspaceRoot, IgnoreRules rules)
    {
        var result = new Dictionary<string, WorkspaceFileInfo>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(PathUtil.IOPath(workspaceRoot)))
            return result;

        WalkWorkspace(workspaceRoot, workspaceRoot, rules, result);
        return result;
    }

    private static void WalkWorkspace(string root, string current, IgnoreRules rules, Dictionary<string, WorkspaceFileInfo> result)
    {
        IEnumerable<string> dirs;
        try { dirs = Directory.EnumerateDirectories(PathUtil.IOPath(current)); }
        catch (UnauthorizedAccessException) { return; }
        catch (DirectoryNotFoundException) { return; }
        catch (IOException) { return; }

        foreach (var dir in dirs.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var dirNorm = UnIo(dir);
            DirectoryInfo di;
            try { di = new DirectoryInfo(PathUtil.IOPath(dirNorm)); } catch { continue; }
            if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            var rel = Rel(root, dirNorm);
            if (rules.IsDirectoryIgnored(rel)) continue;
            WalkWorkspace(root, dirNorm, rules, result);
        }

        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(PathUtil.IOPath(current)); }
        catch (UnauthorizedAccessException) { return; }
        catch (DirectoryNotFoundException) { return; }
        catch (IOException) { return; }

        foreach (var file in files.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var fileNorm = UnIo(file);
            FileInfo fi;
            try { fi = new FileInfo(PathUtil.IOPath(fileNorm)); } catch { continue; }
            if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            var rel = Rel(root, fileNorm);
            if (rules.IsIgnored(rel, isDirectory: false)) continue;

            // Hash lazily? we may need it; but easiest to compute when comparing.
            // We'll compute on demand in BuildDiff.
            result[NormalizeRel(rel)] = new WorkspaceFileInfo
            {
                RelativePath = rel,
                Size = fi.Length,
                LastWriteTimeUtc = ToUtcSafe(fi.LastWriteTimeUtc),
                FullPath = fileNorm,
                Hash = string.Empty
            };
        }
    }

    private sealed class WorkspaceFileInfo
    {
        public string RelativePath { get; set; } = string.Empty;
        public long Size { get; set; }
        public DateTimeOffset LastWriteTimeUtc { get; set; }
        public string FullPath { get; set; } = string.Empty;
        public string Hash { get; set; } = string.Empty;
    }

    private static string Rel(string root, string fullPath)
    {
        var rel = Path.GetRelativePath(UnIo(root), UnIo(fullPath));
        return rel.Replace('\\', '/');
    }

    private static string UnIo(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            return @"\\" + path.Substring(8);
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            return path.Substring(4);
        return path;
    }

    private static string NormalizeRel(string rel) => rel.Replace('\\', '/').TrimStart('/');
    private static DateTimeOffset ToUtcSafe(DateTime dt)
    {
        if (dt.Kind == DateTimeKind.Unspecified)
            dt = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
        else
            dt = dt.ToUniversalTime();
        return new DateTimeOffset(dt);
    }
}



