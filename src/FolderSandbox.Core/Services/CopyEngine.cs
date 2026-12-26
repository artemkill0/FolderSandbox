using System.Runtime.InteropServices;
using FolderSandbox.Core.Models;

namespace FolderSandbox.Core.Services;

internal static class CopyEngine
{
    public static void CopyTree(string sourceRoot, string destRoot, CopyMode mode, IEnumerable<string> defaultExcludes)
    {
        var src = PathUtil.Normalize(sourceRoot);
        var dst = PathUtil.Normalize(destRoot);
        Directory.CreateDirectory(PathUtil.IOPath(dst));

        var rules = IgnoreRules.Build(src, defaultExcludes, loadFsbiIgnore: true);
        CopyDirectoryRecursive(src, dst, src, rules, mode);
    }

    private static void CopyDirectoryRecursive(string sourceRoot, string destRoot, string current, IgnoreRules rules, CopyMode mode)
    {
        IEnumerable<string> dirs;
        try { dirs = Directory.EnumerateDirectories(PathUtil.IOPath(current)); }
        catch (UnauthorizedAccessException) { return; }
        catch (DirectoryNotFoundException) { return; }
        catch (IOException) { return; }

        foreach (var dir in dirs.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            // dir here may be \\?\ prefixed if current was; normalize back for rel calc
            var dirNorm = UnIo(dir);
            DirectoryInfo di;
            try { di = new DirectoryInfo(PathUtil.IOPath(dirNorm)); } catch { continue; }
            if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;

            var rel = Rel(sourceRoot, dirNorm);
            if (rules.IsDirectoryIgnored(rel)) continue;

            var destDir = Path.Combine(destRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(PathUtil.IOPath(destDir));
            try
            {
                Directory.SetCreationTimeUtc(PathUtil.IOPath(destDir), di.CreationTimeUtc);
                Directory.SetLastWriteTimeUtc(PathUtil.IOPath(destDir), di.LastWriteTimeUtc);
            }
            catch { /* best effort */ }

            CopyDirectoryRecursive(sourceRoot, destRoot, dirNorm, rules, mode);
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

            var rel = Rel(sourceRoot, fileNorm);
            if (rules.IsIgnored(rel, isDirectory: false)) continue;

            var destFile = Path.Combine(destRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            var destDir = Path.GetDirectoryName(destFile);
            if (!string.IsNullOrEmpty(destDir))
                Directory.CreateDirectory(PathUtil.IOPath(destDir));

            CopyFile(fileNorm, destFile, mode);
        }
    }

    private static void CopyFile(string source, string dest, CopyMode mode)
    {
        var srcIo = PathUtil.IOPath(source);
        var dstIo = PathUtil.IOPath(dest);

        // IMPORTANT: do NOT hardlink workspace files to source. Hardlinks share content;
        // in-place edits in the workspace would corrupt the source before apply, violating
        // the core invariant. "Fast" mode therefore uses copy (same isolation guarantee).
        // A future safe optimization could use ReFS block cloning (CoW) where available.
        _ = mode;
        File.Copy(srcIo, dstIo, overwrite: false);
        try
        {
            // Best-effort preserve timestamps/attributes.
            var attrs = File.GetAttributes(srcIo);
            File.SetAttributes(dstIo, attrs);
            File.SetCreationTimeUtc(dstIo, File.GetCreationTimeUtc(srcIo));
            File.SetLastWriteTimeUtc(dstIo, File.GetLastWriteTimeUtc(srcIo));
        }
        catch { /* best effort */ }
    }

    private static string Rel(string root, string fullPath)
    {
        // Normalize both to non-\\?\ form for relative calc
        var r = UnIo(root);
        var f = UnIo(fullPath);
        return Path.GetRelativePath(r, f).Replace('\\', '/');
    }

    private static string UnIo(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            return @"\\" + path.Substring(8);
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            return path.Substring(4);
        return path;
    }
}
