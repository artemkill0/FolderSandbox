namespace FolderSandbox.Core.Services;

internal static class TextFileUtil
{
    public static bool IsProbablyBinary(string path, int sampleSize = 8192)
    {
        try
        {
            using var stream = new FileStream(PathUtil.IOPath(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buf = new byte[sampleSize];
            int read = stream.Read(buf, 0, buf.Length);
            if (read <= 0) return false;
            for (int i = 0; i < read; i++)
            {
                if (buf[i] == 0) return true; // NUL byte => binary
            }
            return false;
        }
        catch
        {
            // If we can't read it as text, treat as binary.
            return true;
        }
    }

    public static string[] ReadLinesSafe(string path)
    {
        try
        {
            return File.ReadAllLines(PathUtil.IOPath(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
        {
            // fallback: read as UTF8 with replacement
            var text = File.ReadAllText(PathUtil.IOPath(path), System.Text.Encoding.UTF8);
            return text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
        }
    }
}
