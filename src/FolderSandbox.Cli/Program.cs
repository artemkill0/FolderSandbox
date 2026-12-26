using System.Text.Json;
using FolderSandbox.Core.Models;
using FolderSandbox.Core.Services;

namespace FolderSandbox.Cli;

public static class Program
{
    private static readonly JsonSerializerOptions JsonOut = new(JsonUtil.Options)
    {
        WriteIndented = false
    };

    public static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0 || IsHelp(args[0]))
            {
                PrintHelp();
                return 0;
            }

            var cmd = args[0].ToLowerInvariant();
            var rest = args.Skip(1).ToArray();

            return cmd switch
            {
                "run" => RunCommand(rest),
                "shell" => ShellCommand(rest),
                "diff" => DiffCommand(rest),
                "apply" => ApplyCommand(rest),
                "discard" => DiscardCommand(rest),
                "list" => ListCommand(rest),
                "clean" => CleanCommand(rest),
                "help" or "--help" or "-h" => HelpCommand(),
                _ => Unknown(cmd)
            };
        }
        catch (Exception ex)
        {
            Logger.Error("CLI fatal error", ex);
            Console.Error.WriteLine("fsb: error: " + ex.Message);
            return 1;
        }
    }

    private static int RunCommand(string[] args)
    {
        var (opts, command) = SplitAtDoubleDash(args);
        bool json = HasFlag(opts, "--json");
        string? modeStr = GetOption(opts, "--mode");
        string? preset = GetOption(opts, "--preset");
        string? folder = GetPositional(opts, new HashSet<string> { "--mode", "--preset" });

        if (string.IsNullOrWhiteSpace(folder))
            return Error(json, "run: <folder> is required.", 1);
        if (command.Count == 0)
            return Error(json, "run: command is required after -- (example: fsb run <folder> -- cmd /c echo hi).", 1);

        var mode = ParseMode(modeStr);
        var service = new SandboxService();

        var (meta, diff, exitCode) = service.RunAsync(folder, mode, preset, command, CancellationToken.None)
            .GetAwaiter().GetResult();

        if (json)
        {
            WriteJson(new
            {
                ok = true,
                command = "run",
                sessionId = meta.SessionId,
                sourcePath = meta.SourcePath,
                sandboxPath = meta.SandboxPath,
                workspacePath = service.Store.WorkspacePath(meta.SessionId),
                mode = meta.Mode.ToString().ToLowerInvariant(),
                commandExitCode = exitCode,
                diff = DiffSummary(diff)
            });
        }
        else
        {
            Console.WriteLine($"Session:  {meta.SessionId}");
            Console.WriteLine($"Source:   {meta.SourcePath}");
            Console.WriteLine($"Workspace:{service.Store.WorkspacePath(meta.SessionId)}");
            Console.WriteLine($"Mode:     {meta.Mode}");
            Console.WriteLine($"Command exit code: {exitCode}");
            if (diff != null)
                PrintDiffSummary(diff);
            Console.WriteLine();
            Console.WriteLine("Use 'fsb diff {0}' to review, 'fsb apply {0} --all' to apply.", meta.SessionId);
        }

        // Exit 0 means fsb itself succeeded; command exit code is reported.
        return 0;
    }

    private static int ShellCommand(string[] args)
    {
        bool json = HasFlag(args, "--json");
        string? modeStr = GetOption(args, "--mode");
        string? folder = GetPositional(args, new HashSet<string> { "--mode" });

        if (string.IsNullOrWhiteSpace(folder))
            return Error(json, "shell: <folder> is required.", 1);

        var mode = ParseMode(modeStr);
        var service = new SandboxService();
        var meta = service.OpenShellAsync(folder, mode, CancellationToken.None).GetAwaiter().GetResult();
        var report = service.LoadReport(meta.SessionId);

        if (json)
        {
            WriteJson(new
            {
                ok = true,
                command = "shell",
                sessionId = meta.SessionId,
                sourcePath = meta.SourcePath,
                sandboxPath = meta.SandboxPath,
                workspacePath = service.Store.WorkspacePath(meta.SessionId),
                mode = meta.Mode.ToString().ToLowerInvariant(),
                shellExitCode = meta.ExitCode,
                diff = DiffSummary(report)
            });
        }
        else
        {
            Console.WriteLine($"Session:  {meta.SessionId}");
            Console.WriteLine($"Source:   {meta.SourcePath}");
            Console.WriteLine($"Workspace:{service.Store.WorkspacePath(meta.SessionId)}");
            Console.WriteLine($"Shell exit code: {meta.ExitCode}");
            if (report != null) PrintDiffSummary(report);
            Console.WriteLine();
            Console.WriteLine("Use 'fsb diff {0}' to review, 'fsb apply {0} --all' to apply.", meta.SessionId);
        }

        return 0;
    }

    private static int DiffCommand(string[] args)
    {
        bool json = HasFlag(args, "--json");
        string? sessionId = GetPositional(args, new HashSet<string>());
        if (string.IsNullOrWhiteSpace(sessionId))
            return Error(json, "diff: <session-id> is required.", 1);

        var service = new SandboxService();
        var report = service.DiffAsync(sessionId, CancellationToken.None).GetAwaiter().GetResult();

        if (json)
        {
            WriteJson(new
            {
                ok = true,
                command = "diff",
                sessionId = report.SessionId,
                sourcePath = report.SourcePath,
                sandboxPath = report.SandboxPath,
                added = report.Added,
                modified = report.Modified,
                deleted = report.Deleted,
                entries = report.Entries.Select(e => new
                {
                    path = e.RelativePath,
                    kind = e.Kind.ToString().ToLowerInvariant(),
                    sizeBefore = e.SizeBefore,
                    sizeAfter = e.SizeAfter,
                    modifiedBeforeUtc = e.ModifiedBeforeUtc,
                    modifiedAfterUtc = e.ModifiedAfterUtc,
                    hashBefore = e.HashBefore,
                    hashAfter = e.HashAfter,
                    isBinary = e.IsBinary,
                    isText = e.IsText,
                    note = e.Note,
                    textDiff = e.TextDiff
                })
            });
        }
        else
        {
            Console.WriteLine($"Session: {report.SessionId}");
            Console.WriteLine($"Source:  {report.SourcePath}");
            PrintDiffSummary(report);
            Console.WriteLine();
            foreach (var e in report.Entries)
            {
                var kind = e.Kind.ToString().ToUpperInvariant().PadRight(8);
                Console.WriteLine($"{kind} {e.RelativePath}");
                if (!string.IsNullOrWhiteSpace(e.Note))
                    Console.WriteLine($"         note: {e.Note}");
                if (!string.IsNullOrWhiteSpace(e.TextDiff) && e.IsText)
                {
                    Console.WriteLine(Indent(e.TextDiff, "         "));
                }
            }
        }

        return 0;
    }

    private static int ApplyCommand(string[] args)
    {
        bool json = HasFlag(args, "--json");
        bool all = HasFlag(args, "--all");
        string? conflictStr = GetOption(args, "--conflict");
        var paths = GetOptions(args, "--path");
        string? sessionId = GetPositional(args, new HashSet<string> { "--conflict", "--path" });

        if (string.IsNullOrWhiteSpace(sessionId))
            return Error(json, "apply: <session-id> is required.", 1);
        if (!all && paths.Count == 0)
            return Error(json, "apply: specify --all or --path <relative-path>.", 2);

        var resolution = ParseConflict(conflictStr);
        var service = new SandboxService();

        IReadOnlyList<string>? selected = all ? null : paths;
        var result = service.ApplyAsync(sessionId, selected, resolution, CancellationToken.None).GetAwaiter().GetResult();

        if (json)
        {
            WriteJson(new
            {
                ok = !result.HasConflicts,
                command = "apply",
                sessionId = result.SessionId,
                applied = result.AppliedPaths,
                skipped = result.SkippedPaths,
                conflicts = result.Conflicts.Select(c => new
                {
                    path = c.RelativePath,
                    reason = c.Reason,
                    sourceHashNow = c.SourceHashNow,
                    manifestHash = c.ManifestHash
                })
            });
        }
        else
        {
            Console.WriteLine($"Session: {result.SessionId}");
            Console.WriteLine($"Applied: {result.AppliedPaths.Count}");
            foreach (var p in result.AppliedPaths)
                Console.WriteLine($"  + {p}");
            if (result.SkippedPaths.Count > 0)
            {
                Console.WriteLine($"Skipped: {result.SkippedPaths.Count}");
                foreach (var p in result.SkippedPaths)
                    Console.WriteLine($"  - {p}");
            }
            if (result.Conflicts.Count > 0)
            {
                Console.WriteLine($"Conflicts: {result.Conflicts.Count}");
                foreach (var c in result.Conflicts)
                    Console.WriteLine($"  ! {c.RelativePath}: {c.Reason}");
            }
        }

        return result.HasConflicts ? 2 : 0;
    }

    private static int DiscardCommand(string[] args)
    {
        bool json = HasFlag(args, "--json");
        string? sessionId = GetPositional(args, new HashSet<string>());
        if (string.IsNullOrWhiteSpace(sessionId))
            return Error(json, "discard: <session-id> is required.", 1);

        var service = new SandboxService();
        service.DiscardAsync(sessionId, CancellationToken.None).GetAwaiter().GetResult();

        if (json)
            WriteJson(new { ok = true, command = "discard", sessionId });
        else
            Console.WriteLine($"Discarded session {sessionId}.");

        return 0;
    }

    private static int ListCommand(string[] args)
    {
        bool json = HasFlag(args, "--json");
        var service = new SandboxService();
        var sessions = service.ListSessionsAsync(CancellationToken.None).GetAwaiter().GetResult();

        if (json)
        {
            WriteJson(new
            {
                ok = true,
                command = "list",
                sessions = sessions.Select(s => new
                {
                    sessionId = s.SessionId,
                    sourcePath = s.SourcePath,
                    sandboxPath = s.SandboxPath,
                    createdAt = s.CreatedAt,
                    finishedAt = s.FinishedAt,
                    mode = s.Mode.ToString().ToLowerInvariant(),
                    status = s.Status.ToString().ToLowerInvariant(),
                    command = s.Command,
                    exitCode = s.ExitCode,
                    changeCount = s.ChangeCount,
                    conflictCount = s.ConflictCount
                })
            });
        }
        else
        {
            if (sessions.Count == 0)
            {
                Console.WriteLine("No sessions.");
                return 0;
            }

            foreach (var s in sessions)
            {
                Console.WriteLine($"{s.SessionId}  {s.Status,-16}  {s.Mode,-4}  changes={s.ChangeCount,-4} conflicts={s.ConflictCount,-3}  {s.SourcePath}");
            }
        }

        return 0;
    }

    private static int CleanCommand(string[] args)
    {
        bool json = HasFlag(args, "--json");
        string? daysStr = GetOption(args, "--older-than-days");
        int? days = null;
        if (daysStr != null)
        {
            if (!int.TryParse(daysStr, out var d))
                return Error(json, "clean: --older-than-days must be an integer.", 1);
            days = d;
        }

        var service = new SandboxService();
        int removed = service.CleanAsync(days, CancellationToken.None).GetAwaiter().GetResult();

        if (json)
            WriteJson(new { ok = true, command = "clean", removed, olderThanDays = days ?? service.Config.CleanupDays });
        else
            Console.WriteLine($"Removed {removed} session(s).");

        return 0;
    }

    private static int HelpCommand()
    {
        PrintHelp();
        return 0;
    }

    private static int Unknown(string cmd)
    {
        Console.Error.WriteLine($"fsb: unknown command '{cmd}'.");
        Console.Error.WriteLine("Run 'fsb --help' for usage.");
        return 1;
    }

    private static bool IsHelp(string arg)
    {
        return arg is "-h" or "--help" or "help";
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
FolderSandbox (fsb) - isolated folder sandbox for Windows

Usage:
  fsb run <folder> [--mode fast|full] [--preset <name>] [--json] -- <command...>
  fsb shell <folder> [--mode fast|full] [--json]
  fsb diff <session-id> [--json]
  fsb apply <session-id> [--all | --path <relative-path>] [--conflict overwrite|skip|keep-both] [--json]
  fsb discard <session-id> [--json]
  fsb list [--json]
  fsb clean [--older-than-days <n>] [--json]

Exit codes:
  0  success
  1  error
  2  conflicts / decision required
""");
    }

    private static void PrintDiffSummary(DiffReport diff)
    {
        Console.WriteLine($"Changes: +{diff.Added} ~{diff.Modified} -{diff.Deleted} (total {diff.Entries.Count})");
    }

    private static object? DiffSummary(DiffReport? diff)
    {
        if (diff == null) return null;
        return new
        {
            added = diff.Added,
            modified = diff.Modified,
            deleted = diff.Deleted,
            total = diff.Entries.Count
        };
    }

    private static void WriteJson(object value)
    {
        Console.Out.WriteLine(JsonSerializer.Serialize(value, JsonOut));
    }

    private static int Error(bool json, string message, int exitCode)
    {
        if (json)
            WriteJson(new { ok = false, error = message, exitCode });
        else
            Console.Error.WriteLine("fsb: " + message);
        return exitCode;
    }

    private static (string[] opts, List<string> command) SplitAtDoubleDash(string[] args)
    {
        var idx = Array.IndexOf(args, "--");
        if (idx < 0) return (args, new List<string>());
        var opts = args.Take(idx).ToArray();
        var cmd = args.Skip(idx + 1).ToList();
        return (opts, cmd);
    }

    private static bool HasFlag(string[] args, string name)
    {
        return args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
    }

    private static string? GetOption(string[] args, string name)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Length) return args[i + 1];
                return null;
            }
            if (args[i].StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
                return args[i].Substring(name.Length + 1);
        }
        return null;
    }

    private static List<string> GetOptions(string[] args, string name)
    {
        var list = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Length) { list.Add(args[i + 1]); i++; }
            }
            else if (args[i].StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(args[i].Substring(name.Length + 1));
            }
        }
        return list;
    }

    private static string? GetPositional(string[] args, HashSet<string> optionsWithValue)
    {
        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a == "--json" || a == "--all") continue;
            if (a.StartsWith("--", StringComparison.Ordinal))
            {
                if (a.Contains('=')) continue;
                if (optionsWithValue.Contains(a))
                {
                    i++; // skip value
                    continue;
                }
                // Unknown option: if next is not an option, assume it takes a value to be safe.
                if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    i++;
                }
                continue;
            }
            // positional
            return a;
        }
        return null;
    }

    private static CopyMode ParseMode(string? modeStr)
    {
        if (string.IsNullOrWhiteSpace(modeStr)) return CopyMode.Fast;
        return modeStr.Trim().ToLowerInvariant() switch
        {
            "fast" => CopyMode.Fast,
            "full" => CopyMode.Full,
            _ => throw new ArgumentException($"Unknown mode '{modeStr}'. Expected fast or full.")
        };
    }

    private static ConflictResolution ParseConflict(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return ConflictResolution.Skip;
        return value.Trim().ToLowerInvariant() switch
        {
            "overwrite" => ConflictResolution.Overwrite,
            "skip" => ConflictResolution.Skip,
            "keep-both" or "keepboth" => ConflictResolution.KeepBoth,
            _ => throw new ArgumentException($"Unknown conflict resolution '{value}'. Expected overwrite, skip, or keep-both.")
        };
    }

    private static string Indent(string text, string prefix)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        return string.Join(Environment.NewLine, lines.Select(l => prefix + l));
    }
}
