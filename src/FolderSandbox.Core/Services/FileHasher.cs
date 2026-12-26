namespace FolderSandbox.Core.Services;

internal static class FileHasher
{
    public static string HashFile(string fullPath)
    {
        var p = PathUtil.IOPath(fullPath);
        using var stream = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 1024 * 64, FileOptions.SequentialScan);
        return XxHash64.ComputeHashHex(stream);
    }
}
