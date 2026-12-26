using FolderSandbox.Core.Models;

namespace FolderSandbox.Core.Services;

public static class Logger
{
    private static readonly object _lock = new();
    private const long MaxBytes = 1024 * 1024; // 1 MB

    public static string LogDirectory => AppConfig.LogsDirectory();
    public static string LogPath => Path.Combine(LogDirectory, "fsb.log");

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message) => Write("ERROR", message);

    public static void Error(string message, Exception ex)
    {
        Write("ERROR", message + " :: " + ex);
    }

    private static void Write(string level, string message)
    {
        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(PathUtil.IOPath(LogDirectory));
                var path = LogPath;
                var io = PathUtil.IOPath(path);
                if (File.Exists(io))
                {
                    try
                    {
                        var fi = new FileInfo(io);
                        if (fi.Length >= MaxBytes)
                        {
                            var rotated = path + ".1";
                            var rotatedIo = PathUtil.IOPath(rotated);
                            if (File.Exists(rotatedIo)) File.Delete(rotatedIo);
                            File.Move(io, rotatedIo);
                        }
                    }
                    catch { /* best effort rotation */ }
                }

                var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level}] {message}{Environment.NewLine}";
                File.AppendAllText(PathUtil.IOPath(path), line, new System.Text.UTF8Encoding(false));
            }
        }
        catch
        {
            // Never throw from logger.
        }
    }
}

