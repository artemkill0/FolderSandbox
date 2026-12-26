namespace FolderSandbox.Core.Services;

internal static class PathUtil
{
    public static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Path is required.", nameof(path));

        var full = Path.GetFullPath(path.Trim());
        return TrimTrailingSeparators(full);
    }

    public static string TrimTrailingSeparators(string path)
    {
        if (string.IsNullOrEmpty(path)) return path;
        var root = Path.GetPathRoot(path);
        if (root != null && string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return path;
        return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    public static string ToLongPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return path;
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            // UNC: \\server\share -> \\?\UNC\server\share
            var rest = path.Substring(2);
            return @"\\?\UNC\" + rest;
        }
        if (Path.IsPathRooted(path))
        {
            return @"\\?\" + path;
        }
        return path;
    }

    /// <summary>
    /// Returns a path suitable for IO APIs (adds \\?\ prefix for long paths on Windows).
    /// </summary>
    public static string IOPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return path;
        if (!OperatingSystem.IsWindows()) return path;
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
        // Use prefix for long paths or always-safe normalization when path is absolute.
        if (path.Length >= 240)
            return ToLongPath(path);
        return path;
    }

    public static string GetRelativePathSafe(string basePath, string fullPath)
    {
        var b = TrimTrailingSeparators(Normalize(basePath));
        var f = TrimTrailingSeparators(Normalize(fullPath));
        return Path.GetRelativePath(b, f);
    }

    public static bool IsSubPath(string basePath, string candidate)
    {
        var b = TrimTrailingSeparators(Normalize(basePath)) + Path.DirectorySeparatorChar;
        var c = TrimTrailingSeparators(Normalize(candidate)) + Path.DirectorySeparatorChar;
        return c.StartsWith(b, StringComparison.OrdinalIgnoreCase);
    }
}
