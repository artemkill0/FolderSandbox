using FolderSandbox.Core.Models;

namespace FolderSandbox.Core.Services;

public interface ISandboxService
{
    Task<SessionMeta> CreateSessionAsync(string sourcePath, CopyMode mode, string? command, CancellationToken ct = default);
    Task<DiffReport> DiffAsync(string sessionId, CancellationToken ct = default);
    Task<ApplyResult> ApplyAsync(string sessionId, IReadOnlyList<string>? selectedPaths, ConflictResolution defaultResolution, CancellationToken ct = default);
    Task DiscardAsync(string sessionId, CancellationToken ct = default);
    Task<IReadOnlyList<SessionMeta>> ListSessionsAsync(CancellationToken ct = default);
    Task<int> CleanAsync(int? olderThanDays, CancellationToken ct = default);
}
