namespace FolderSandbox.Core.Models;

public enum CopyMode
{
    Fast,
    Full
}

public enum SessionStatus
{
    Created,
    Ran,
    Applied,
    PartiallyApplied,
    Discarded,
    Failed
}

public enum ChangeKind
{
    Added,
    Modified,
    Deleted,
    Renamed
}

public enum ConflictResolution
{
    Overwrite,
    Skip,
    KeepBoth
}
