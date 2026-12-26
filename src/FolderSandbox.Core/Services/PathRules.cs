namespace FolderSandbox.Core.Services;

public static class PathRules
{
    public static string NormalizeFullPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Path is required.", nameof(path));
        return Path.GetFullPath(path.Trim());
    }

    public static void EnsureDirectory(string path)
    {
        Directory.CreateDirectory(path);
    }
}
