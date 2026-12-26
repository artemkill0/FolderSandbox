using FolderSandbox.Core.Models;

namespace FolderSandbox.Core.Services;

internal static class ManifestBuilder
{
    public static Manifest Build(string sourceRoot, string sessionId, IEnumerable<string> defaultExcludes)
    {
        var root = PathUtil.Normalize(sourceRoot);
        var rules = IgnoreRules.Build(root, defaultExcludes, loadFsbiIgnore: true);
        var manifest = new Manifest
        {
            SessionId = sessionId,
            SourcePath = root,
            CreatedAt = DateTimeOffset.UtcNow,
            Files = new List<ManifestEntry>()
        };

        if (!Directory.Exists(PathUtil.IOPath(root)))
            throw new DirectoryNotFoundException($"Source folder not found: {root}");

        var entries = new List<ManifestEntry>();
        Walk(root, root, rules, entries);
        entries.Sort((a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));
        manifest.Files = entries;
        return manifest;
    }

    private static void Walk(string root, string current, IgnoreRules rules, List<ManifestEntry> entries)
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
            try { di = new DirectoryInfo(PathUtil.IOPath(dirNorm)); }
            catch { continue; }

            if ((di.Attributes & FileAttributes.ReparsePoint) != 0)
                continue;

            var rel = Rel(root, dirNorm);
            if (rules.IsDirectoryIgnored(rel))
                continue;

            entries.Add(new ManifestEntry
            {
                RelativePath = rel,
                Size = 0,
                LastWriteTimeUtc = ToUtcSafe(di.LastWriteTimeUtc),
                Hash = string.Empty,
                IsDirectory = true
            });

            Walk(root, dirNorm, rules, entries);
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
            try { fi = new FileInfo(PathUtil.IOPath(fileNorm)); }
            catch { continue; }

            if ((fi.Attributes & FileAttributes.ReparsePoint) != 0)
                continue;

            var rel = Rel(root, fileNorm);
            if (rules.IsIgnored(rel, isDirectory: false))
                continue;

            string hash;
            try
            {
                hash = FileHasher.HashFile(fileNorm);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"Failed to hash file '{fileNorm}': {ex.Message}", ex);
            }

            entries.Add(new ManifestEntry
            {
                RelativePath = rel,
                Size = fi.Length,
                LastWriteTimeUtc = ToUtcSafe(fi.LastWriteTimeUtc),
                Hash = hash,
                IsDirectory = false
            });
        }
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

    private static DateTimeOffset ToUtcSafe(DateTime dt)
    {
        if (dt.Kind == DateTimeKind.Unspecified)
            dt = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
        else
            dt = dt.ToUniversalTime();
        return new DateTimeOffset(dt);
    }
}
