using System.Diagnostics;
using System.IO;
using System.Text;

namespace FolderSandbox.Gui.Services;

public sealed record ProcessRunResult(int ExitCode, string StdOut, string StdErr, TimeSpan Duration);

public static class ProcessRunner
{
    public static async Task<ProcessRunResult> RunAsync(
        string commandLine,
        string workingDirectory,
        Action<string>? onOutputLine = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
            throw new ArgumentException("Command is required.", nameof(commandLine));

        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            // /d disables AutoRun; /c runs the command then exits.
            Arguments = "/d /c " + commandLine,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var sw = Stopwatch.StartNew();

        proc.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stdout) stdout.AppendLine(e.Data);
            onOutputLine?.Invoke(e.Data);
        };
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stderr) stderr.AppendLine(e.Data);
            onOutputLine?.Invoke("[err] " + e.Data);
        };

        if (!proc.Start())
            throw new InvalidOperationException("Failed to start process.");

        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        using var reg = ct.Register(() =>
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { /* best effort */ }
        });

        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        // Ensure async output handlers flush.
        proc.WaitForExit();
        sw.Stop();

        lock (stdout)
        lock (stderr)
        {
            return new ProcessRunResult(proc.ExitCode, stdout.ToString(), stderr.ToString(), sw.Elapsed);
        }
    }

    public static void OpenShell(string workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(workingDirectory) || !Directory.Exists(workingDirectory))
            throw new DirectoryNotFoundException($"Workspace directory not found: {workingDirectory}");

        var comspec = Environment.GetEnvironmentVariable("ComSpec");
        var shell = string.IsNullOrWhiteSpace(comspec) ? "cmd.exe" : comspec;
        var psi = new ProcessStartInfo
        {
            FileName = shell,
            WorkingDirectory = workingDirectory,
            UseShellExecute = true,
        };
        Process.Start(psi);
    }
}
