namespace FolderSandbox.Cli;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 0 || args.Contains("--help") || args.Contains("-h"))
        {
            PrintHelp();
            return 0;
        }

        Console.Error.WriteLine("fsb: not implemented yet. See README.md for planned commands.");
        return 1;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
FolderSandbox (fsb) - isolated folder sandbox for Windows

Usage:
  fsb run <folder> [--mode fast|full] [--preset <name>] [--json] -- <command...>
  fsb shell <folder> [--mode fast|full] [--json]
  fsb diff <session-id> [--json]
  fsb apply <session-id> [--all | --path <relative-path>] [--json]
  fsb discard <session-id> [--json]
  fsb list [--json]
  fsb clean [--older-than-days <n>] [--json]

Exit codes:
  0  success
  1  error
  2  conflicts / decision required
""");
    }
}
