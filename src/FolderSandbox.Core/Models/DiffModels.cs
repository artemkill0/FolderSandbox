namespace FolderSandbox.Core.Models;

public sealed class DiffEntry
{
    public string RelativePath { get; set; } = string.Empty;
    public ChangeKind Kind { get; set; }
    public long? SizeBefore { get; set; }
    public long? SizeAfter { get; set; }
    public DateTimeOffset? ModifiedBeforeUtc { get; set; }
    public DateTimeOffset? ModifiedAfterUtc { get; set; }
    public string? HashBefore { get; set; }
    public string? HashAfter { get; set; }
    public bool IsBinary { get; set; }
    public bool IsText { get; set; }
    public string? TextDiff { get; set; } // unified diff for text files (Myers)
    public string? Note { get; set; } // e.g. "binary file; metadata only"
}

public sealed class DiffReport
{
    public string SessionId { get; set; } = string.Empty;
    public string SourcePath { get; set; } = string.Empty;
    public string SandboxPath { get; set; } = string.Empty;
    public DateTimeOffset GeneratedAt { get; set; }
    public List<DiffEntry> Entries { get; set; } = new();
    public int Added => Entries.Count(e => e.Kind == ChangeKind.Added);
    public int Modified => Entries.Count(e => e.Kind == ChangeKind.Modified);
    public int Deleted => Entries.Count(e => e.Kind == ChangeKind.Deleted);
    public int Renamed => Entries.Count(e => e.Kind == ChangeKind.Renamed);
}

public sealed class ApplyResult
{
    public string SessionId { get; set; } = string.Empty;
    public DateTimeOffset AppliedAt { get; set; }
    public List<string> AppliedPaths { get; set; } = new();
    public List<ConflictInfo> Conflicts { get; set; } = new();
    public List<string> SkippedPaths { get; set; } = new();
    public bool HasConflicts => Conflicts.Count > 0;
}

public sealed class ConflictInfo
{
    public string RelativePath { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string? SourceHashNow { get; set; }
    public string? ManifestHash { get; set; }
}
