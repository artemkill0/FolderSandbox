namespace FolderSandbox.Core.Models;

public sealed class ManifestEntry
{
    public string RelativePath { get; set; } = string.Empty;
    public long Size { get; set; }
    public DateTimeOffset LastWriteTimeUtc { get; set; }
    public string Hash { get; set; } = string.Empty; // xxHash64 hex
    public bool IsDirectory { get; set; }
}

public sealed class Manifest
{
    public string SessionId { get; set; } = string.Empty;
    public string SourcePath { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public List<ManifestEntry> Files { get; set; } = new();
}
