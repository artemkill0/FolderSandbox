namespace FolderSandbox.Core.Models;

public sealed class SessionMeta
{
    public string SessionId { get; set; } = string.Empty;
    public string SourcePath { get; set; } = string.Empty;
    public string SandboxPath { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public CopyMode Mode { get; set; } = CopyMode.Fast;
    public string? Command { get; set; }
    public int? ExitCode { get; set; }
    public SessionStatus Status { get; set; } = SessionStatus.Created;
    public int ChangeCount { get; set; }
    public int ConflictCount { get; set; }
}
