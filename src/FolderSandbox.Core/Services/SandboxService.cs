using System.Diagnostics;
using FolderSandbox.Core.Models;

namespace FolderSandbox.Core.Services;

public sealed class SandboxService : ISandboxService
{
    private readonly SessionStore _store;
    private readonly AppConfig _config;

    public SandboxService(AppConfig? config = null)
    {
        _config = config ?? ConfigStore.LoadConfig();
        _store = new SessionStore(_config.SandboxStorageRoot);
    }

    internal SessionStore Store => _store;
    public string GetWorkspacePath(string sessionId) => _store.WorkspacePath(sessionId);
    public string GetSessionDir(string sessionId) => _store.SessionDir(sessionId);
    public AppConfig Config => _config;

    public async Task<SessionMeta> CreateSessionAsync(string sourcePath, CopyMode mode, string? command, CancellationToken ct = default)
    {
        var source = PathUtil.Normalize(sourcePath);
        if (!Directory.Exists(PathUtil.IOPath(source)))
            throw new DirectoryNotFoundException($"Source folder not found: {source}");

        var sessionId = SessionStore.NewSessionId();
        var sessionDir = _store.SessionDir(sessionId);
        var workspace = _store.WorkspacePath(sessionId);
        Directory.CreateDirectory(PathUtil.IOPath(sessionDir));
        Directory.CreateDirectory(PathUtil.IOPath(workspace));

        var meta = new SessionMeta
        {
            SessionId = sessionId,
            SourcePath = source,
            SandboxPath = sessionDir,
            CreatedAt = DateTimeOffset.UtcNow,
            Mode = mode,
            Command = command,
            Status = SessionStatus.Created
        };

        try
        {
            Logger.Info($"Creating session {sessionId} for '{source}' mode={mode}");

            // Manifest (source snapshot)
            var manifest = ManifestBuilder.Build(source, sessionId, _config.DefaultExcludes);
            _store.SaveManifest(manifest);

            // Copy to workspace
            CopyEngine.CopyTree(source, workspace, mode, _config.DefaultExcludes);

            _store.SaveMeta(meta);
            Logger.Info($"Session {sessionId} created. Files={manifest.Files.Count(f => !f.IsDirectory)}");
            return meta;
        }
        catch (Exception ex)
        {
            meta.Status = SessionStatus.Failed;
            meta.FinishedAt = DateTimeOffset.UtcNow;
            try { _store.SaveMeta(meta); } catch { /* best effort */ }
            Logger.Error($"Failed to create session {sessionId}", ex);
            throw;
        }
    }

    public Task<DiffReport> DiffAsync(string sessionId, CancellationToken ct = default)
    {
        var meta = _store.LoadMeta(sessionId);
        var manifest = _store.LoadManifest(sessionId);
        var report = DiffEngine.BuildDiff(meta, manifest, _config.DefaultExcludes);
        _store.SaveReport(sessionId, report);

        // Update meta summary
        meta.ChangeCount = report.Entries.Count;
        // ConflictCount is known at apply time; keep existing.
        _store.SaveMeta(meta);

        Logger.Info($"Diff session {sessionId}: +{report.Added} ~{report.Modified} -{report.Deleted}");
        return Task.FromResult(report);
    }

    public Task<ApplyResult> ApplyAsync(string sessionId, IReadOnlyList<string>? selectedPaths, ConflictResolution defaultResolution, CancellationToken ct = default)
    {
        var meta = _store.LoadMeta(sessionId);
        var manifest = _store.LoadManifest(sessionId);
        var report = DiffEngine.BuildDiff(meta, manifest, _config.DefaultExcludes);

        var selected = NormalizeSelected(selectedPaths);
        bool applyAll = selected == null;

        var result = new ApplyResult
        {
            SessionId = sessionId,
            AppliedAt = DateTimeOffset.UtcNow
        };

        var workspace = _store.WorkspacePath(sessionId);
        var sourceRoot = meta.SourcePath;

        foreach (var entry in report.Entries)
        {
            ct.ThrowIfCancellationRequested();

            if (!applyAll && !selected!.Contains(NormalizeRel(entry.RelativePath)))
                continue;

            try
            {
                ApplyEntry(entry, manifest, workspace, sourceRoot, defaultResolution, result);
            }
            catch (Exception ex)
            {
                // A hard failure for this entry: record as conflict-like error but keep going.
                result.Conflicts.Add(new ConflictInfo
                {
                    RelativePath = entry.RelativePath,
                    Reason = $"apply error: {ex.Message}"
                });
            }
        }

        // Save report and meta
        _store.SaveReport(sessionId, report);

        meta.ChangeCount = report.Entries.Count;
        meta.ConflictCount = result.Conflicts.Count;
        if (result.AppliedPaths.Count > 0 && result.Conflicts.Count > 0)
        {
            meta.Status = SessionStatus.PartiallyApplied;
        }
        else if (result.AppliedPaths.Count > 0 && result.Conflicts.Count == 0)
        {
            // If this was a selective apply, there may still be other pending changes.
            meta.Status = applyAll ? SessionStatus.Applied : SessionStatus.PartiallyApplied;
        }
        else if (result.Conflicts.Count > 0)
        {
            // Don't downgrade an already-applied session.
            if (meta.Status != SessionStatus.PartiallyApplied && meta.Status != SessionStatus.Applied)
                meta.Status = SessionStatus.Ran;
        }
        _store.SaveMeta(meta);

        Logger.Info($"Apply session {sessionId}: applied={result.AppliedPaths.Count} conflicts={result.Conflicts.Count} skipped={result.SkippedPaths.Count}");
        return Task.FromResult(result);
    }

    public Task DiscardAsync(string sessionId, CancellationToken ct = default)
    {
        var meta = _store.LoadMeta(sessionId);
        // Delete workspace and session dir
        _store.DeleteSession(sessionId);
        Logger.Info($"Discarded session {sessionId} ({meta.SourcePath})");
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<SessionMeta>> ListSessionsAsync(CancellationToken ct = default)
    {
        return Task.FromResult(_store.ListSessions());
    }

    public Task<int> CleanAsync(int? olderThanDays, CancellationToken ct = default)
    {
        var days = olderThanDays ?? _config.CleanupDays;
        if (days < 0) days = 0;
        var cutoff = DateTimeOffset.UtcNow.AddDays(-days);
        var sessions = _store.ListSessions();
        int removed = 0;
        foreach (var s in sessions)
        {
            ct.ThrowIfCancellationRequested();
            // Clean only finished/discarded/applied/failed or old created sessions.
            var ageBasis = s.FinishedAt ?? s.CreatedAt;
            if (ageBasis <= cutoff)
            {
                try
                {
                    _store.DeleteSession(s.SessionId);
                    removed++;
                    Logger.Info($"Cleaned session {s.SessionId}");
                }
                catch (Exception ex)
                {
                    Logger.Error($"Failed to clean session {s.SessionId}", ex);
                }
            }
        }
        return Task.FromResult(removed);
    }

    // --- Extra helpers for CLI ---

    public SessionMeta LoadSession(string sessionId) => _store.LoadMeta(sessionId);
    public Manifest LoadManifest(string sessionId) => _store.LoadManifest(sessionId);
    public DiffReport? LoadReport(string sessionId) => _store.LoadReport(sessionId);

    public async Task<(SessionMeta Meta, DiffReport? Diff, int CommandExitCode)> RunAsync(
        string sourcePath,
        CopyMode mode,
        string? presetName,
        IReadOnlyList<string> command,
        CancellationToken ct = default)
    {
        var preset = !string.IsNullOrWhiteSpace(presetName) ? ConfigStore.FindPreset(presetName) : null;
        var effectiveMode = preset?.Mode ?? mode;
        var commandText = command.Count > 0 ? string.Join(" ", command) : preset?.Command;

        var meta = await CreateSessionAsync(sourcePath, effectiveMode, commandText, ct).ConfigureAwait(false);

        int exitCode = 0;
        if (command.Count > 0)
        {
            exitCode = await RunCommandInWorkspaceAsync(meta, command, ct).ConfigureAwait(false);
        }
        else if (!string.IsNullOrWhiteSpace(preset?.Command))
        {
            // Run preset command via shell
            exitCode = await RunShellCommandAsync(meta, preset!.Command!, ct).ConfigureAwait(false);
        }
        else
        {
            // Nothing to run; just created.
            meta.Status = SessionStatus.Created;
            _store.SaveMeta(meta);
            return (meta, null, 0);
        }

        meta.ExitCode = exitCode;
        meta.FinishedAt = DateTimeOffset.UtcNow;
        meta.Status = exitCode == 0 ? SessionStatus.Ran : SessionStatus.Ran; // Ran even if command failed; exit code captures it
        _store.SaveMeta(meta);

        var diff = await DiffAsync(meta.SessionId, ct).ConfigureAwait(false);
        meta.ChangeCount = diff.Entries.Count;
        _store.SaveMeta(meta);

        return (meta, diff, exitCode);
    }

    public async Task<int> RunCommandInWorkspaceAsync(SessionMeta meta, IReadOnlyList<string> command, CancellationToken ct = default)
    {
        if (command.Count == 0) return 0;
        var workspace = _store.WorkspacePath(meta.SessionId);
        var psi = new ProcessStartInfo
        {
            FileName = command[0],
            WorkingDirectory = workspace,
            UseShellExecute = false,
        };
        for (int i = 1; i < command.Count; i++)
            psi.ArgumentList.Add(command[i]);

        psi.Environment["FSB_SOURCE"] = meta.SourcePath;
        psi.Environment["FSB_SANDBOX"] = workspace;
        psi.Environment["FSB_SESSION_ID"] = meta.SessionId;

        Logger.Info($"Run session {meta.SessionId}: {string.Join(" ", command)}");

        using var proc = Process.Start(psi);
        if (proc == null)
            throw new InvalidOperationException("Failed to start process.");

        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        return proc.ExitCode;
    }

    public async Task<int> RunShellCommandAsync(SessionMeta meta, string commandLine, CancellationToken ct = default)
    {
        var workspace = _store.WorkspacePath(meta.SessionId);
        var psi = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("COMSPEC") ?? "cmd.exe",
            WorkingDirectory = workspace,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add("/C");
        psi.ArgumentList.Add(commandLine);

        psi.Environment["FSB_SOURCE"] = meta.SourcePath;
        psi.Environment["FSB_SANDBOX"] = workspace;
        psi.Environment["FSB_SESSION_ID"] = meta.SessionId;

        Logger.Info($"Run(session {meta.SessionId}) shell command: {commandLine}");
        using var proc = Process.Start(psi);
        if (proc == null)
            throw new InvalidOperationException("Failed to start process.");
        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        return proc.ExitCode;
    }

    public async Task<SessionMeta> OpenShellAsync(string sourcePath, CopyMode mode, CancellationToken ct = default)
    {
        var meta = await CreateSessionAsync(sourcePath, mode, command: null, ct).ConfigureAwait(false);
        var workspace = _store.WorkspacePath(meta.SessionId);

        var psi = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("COMSPEC") ?? "cmd.exe",
            WorkingDirectory = workspace,
            UseShellExecute = false,
        };
        psi.Environment["FSB_SOURCE"] = meta.SourcePath;
        psi.Environment["FSB_SANDBOX"] = workspace;
        psi.Environment["FSB_SESSION_ID"] = meta.SessionId;

        Logger.Info($"Shell session {meta.SessionId} in '{workspace}'");
        using var proc = Process.Start(psi);
        if (proc == null)
            throw new InvalidOperationException("Failed to start shell.");

        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        meta.ExitCode = proc.ExitCode;
        meta.FinishedAt = DateTimeOffset.UtcNow;
        meta.Status = SessionStatus.Ran;
        meta.Command = "cmd.exe (interactive shell)";
        _store.SaveMeta(meta);

        // auto-diff
        var diff = DiffEngine.BuildDiff(meta, _store.LoadManifest(meta.SessionId), _config.DefaultExcludes);
        _store.SaveReport(meta.SessionId, diff);
        meta.ChangeCount = diff.Entries.Count;
        _store.SaveMeta(meta);

        return meta;
    }

    private static void ApplyEntry(DiffEntry entry, Manifest manifest, string workspace, string sourceRoot, ConflictResolution resolution, ApplyResult result)
    {
        var rel = entry.RelativePath.Replace('/', Path.DirectorySeparatorChar);
        var workspacePath = Path.Combine(workspace, rel);
        var sourcePath = Path.Combine(sourceRoot, rel);

        var manifestEntry = manifest.Files.FirstOrDefault(f => !f.IsDirectory && string.Equals(NormalizeRel(f.RelativePath), NormalizeRel(entry.RelativePath), StringComparison.OrdinalIgnoreCase));

        switch (entry.Kind)
        {
            case ChangeKind.Added:
                ApplyAdded(entry, workspacePath, sourcePath, manifestEntry, resolution, result);
                break;
            case ChangeKind.Modified:
                ApplyModified(entry, workspacePath, sourcePath, manifestEntry, resolution, result);
                break;
            case ChangeKind.Deleted:
                ApplyDeleted(entry, sourcePath, manifestEntry, resolution, result);
                break;
            default:
                result.SkippedPaths.Add(entry.RelativePath);
                break;
        }
    }

    private static void ApplyAdded(DiffEntry entry, string workspacePath, string sourcePath, ManifestEntry? manifestEntry, ConflictResolution resolution, ApplyResult result)
    {
        if (File.Exists(PathUtil.IOPath(sourcePath)))
        {
            // Source now has this file (wasn't in manifest) => conflict
            var sourceHash = TryHash(sourcePath);
            var conflict = new ConflictInfo
            {
                RelativePath = entry.RelativePath,
                Reason = "source already has a file that did not exist in session snapshot",
                SourceHashNow = sourceHash,
                ManifestHash = manifestEntry?.Hash
            };

            switch (resolution)
            {
                case ConflictResolution.Overwrite:
                    AtomicCopy(workspacePath, sourcePath);
                    result.AppliedPaths.Add(entry.RelativePath);
                    return;
                case ConflictResolution.KeepBoth:
                    var conflictPath = NextConflictPath(sourcePath);
                    AtomicCopy(workspacePath, conflictPath);
                    result.Conflicts.Add(conflict);
                    result.SkippedPaths.Add(entry.RelativePath);
                    return;
                case ConflictResolution.Skip:
                default:
                    result.Conflicts.Add(conflict);
                    result.SkippedPaths.Add(entry.RelativePath);
                    return;
            }
        }

        Directory.CreateDirectory(PathUtil.IOPath(Path.GetDirectoryName(sourcePath)!));
        AtomicCopy(workspacePath, sourcePath);
        result.AppliedPaths.Add(entry.RelativePath);
    }

    private static void ApplyModified(DiffEntry entry, string workspacePath, string sourcePath, ManifestEntry? manifestEntry, ConflictResolution resolution, ApplyResult result)
    {
        if (!File.Exists(PathUtil.IOPath(sourcePath)))
        {
            // Source file missing now (deleted since snapshot) => conflict
            var conflict = new ConflictInfo
            {
                RelativePath = entry.RelativePath,
                Reason = "source file is missing (changed since session snapshot)",
                SourceHashNow = null,
                ManifestHash = manifestEntry?.Hash
            };

            switch (resolution)
            {
                case ConflictResolution.Overwrite:
                    Directory.CreateDirectory(PathUtil.IOPath(Path.GetDirectoryName(sourcePath)!));
                    AtomicCopy(workspacePath, sourcePath);
                    result.AppliedPaths.Add(entry.RelativePath);
                    return;
                case ConflictResolution.KeepBoth:
                    // Keep "both": restore nothing to original name except maybe not possible; write workspace as conflict copy.
                    Directory.CreateDirectory(PathUtil.IOPath(Path.GetDirectoryName(sourcePath)!));
                    var conflictPath = NextConflictPath(sourcePath);
                    AtomicCopy(workspacePath, conflictPath);
                    result.Conflicts.Add(conflict);
                    result.SkippedPaths.Add(entry.RelativePath);
                    return;
                case ConflictResolution.Skip:
                default:
                    result.Conflicts.Add(conflict);
                    result.SkippedPaths.Add(entry.RelativePath);
                    return;
            }
        }

        var sourceHashNow = TryHash(sourcePath);
        var manifestHash = manifestEntry?.Hash;
        bool sourceChangedSinceSnapshot = manifestHash != null && !string.Equals(sourceHashNow, manifestHash, StringComparison.OrdinalIgnoreCase);

        if (sourceChangedSinceSnapshot)
        {
            var conflict = new ConflictInfo
            {
                RelativePath = entry.RelativePath,
                Reason = "source changed since session snapshot",
                SourceHashNow = sourceHashNow,
                ManifestHash = manifestHash
            };

            switch (resolution)
            {
                case ConflictResolution.Overwrite:
                    AtomicCopy(workspacePath, sourcePath);
                    result.AppliedPaths.Add(entry.RelativePath);
                    return;
                case ConflictResolution.KeepBoth:
                    var conflictPath = NextConflictPath(sourcePath);
                    AtomicCopy(workspacePath, conflictPath);
                    result.Conflicts.Add(conflict);
                    result.SkippedPaths.Add(entry.RelativePath);
                    return;
                case ConflictResolution.Skip:
                default:
                    result.Conflicts.Add(conflict);
                    result.SkippedPaths.Add(entry.RelativePath);
                    return;
            }
        }

        // No conflict: source matches snapshot.
        AtomicCopy(workspacePath, sourcePath);
        result.AppliedPaths.Add(entry.RelativePath);
    }

    private static void ApplyDeleted(DiffEntry entry, string sourcePath, ManifestEntry? manifestEntry, ConflictResolution resolution, ApplyResult result)
    {
        if (!File.Exists(PathUtil.IOPath(sourcePath)))
        {
            // Already gone - nothing to do.
            result.AppliedPaths.Add(entry.RelativePath);
            return;
        }

        var sourceHashNow = TryHash(sourcePath);
        var manifestHash = manifestEntry?.Hash;
        bool sourceChangedSinceSnapshot = manifestHash != null && !string.Equals(sourceHashNow, manifestHash, StringComparison.OrdinalIgnoreCase);

        if (sourceChangedSinceSnapshot)
        {
            var conflict = new ConflictInfo
            {
                RelativePath = entry.RelativePath,
                Reason = "source changed since session snapshot (delete conflict)",
                SourceHashNow = sourceHashNow,
                ManifestHash = manifestHash
            };

            switch (resolution)
            {
                case ConflictResolution.Overwrite:
                    File.Delete(PathUtil.IOPath(sourcePath));
                    result.AppliedPaths.Add(entry.RelativePath);
                    return;
                case ConflictResolution.KeepBoth:
                    // Keep source (do not delete). Nothing to write from workspace because it was deleted.
                    result.Conflicts.Add(conflict);
                    result.SkippedPaths.Add(entry.RelativePath);
                    return;
                case ConflictResolution.Skip:
                default:
                    result.Conflicts.Add(conflict);
                    result.SkippedPaths.Add(entry.RelativePath);
                    return;
            }
        }

        // Safe to delete.
        File.Delete(PathUtil.IOPath(sourcePath));
        result.AppliedPaths.Add(entry.RelativePath);
    }

    private static void AtomicCopy(string sourceFile, string destFile)
    {
        var destDir = Path.GetDirectoryName(destFile);
        if (!string.IsNullOrEmpty(destDir))
            Directory.CreateDirectory(PathUtil.IOPath(destDir));

        var tmp = destFile + ".fsbtmp." + Guid.NewGuid().ToString("N");
        File.Copy(PathUtil.IOPath(sourceFile), PathUtil.IOPath(tmp), overwrite: false);
        try
        {
            // Preserve basic attributes/timestamps from workspace file.
            try
            {
                File.SetCreationTimeUtc(PathUtil.IOPath(tmp), File.GetCreationTimeUtc(PathUtil.IOPath(sourceFile)));
                File.SetLastWriteTimeUtc(PathUtil.IOPath(tmp), File.GetLastWriteTimeUtc(PathUtil.IOPath(sourceFile)));
                var attrs = File.GetAttributes(PathUtil.IOPath(sourceFile));
                File.SetAttributes(PathUtil.IOPath(tmp), attrs);
            }
            catch { /* best effort */ }

            if (File.Exists(PathUtil.IOPath(destFile)))
            {
                // Replace is atomic on same volume.
                File.Replace(PathUtil.IOPath(tmp), PathUtil.IOPath(destFile), null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(PathUtil.IOPath(tmp), PathUtil.IOPath(destFile));
            }
        }
        catch
        {
            try { if (File.Exists(PathUtil.IOPath(tmp))) File.Delete(PathUtil.IOPath(tmp)); } catch { }
            throw;
        }
    }

    private static string NextConflictPath(string sourcePath)
    {
        var candidate = sourcePath + ".fsb-conflict";
        if (!File.Exists(PathUtil.IOPath(candidate))) return candidate;
        for (int i = 1; i < 10000; i++)
        {
            candidate = sourcePath + ".fsb-conflict-" + i;
            if (!File.Exists(PathUtil.IOPath(candidate))) return candidate;
        }
        return sourcePath + ".fsb-conflict-" + Guid.NewGuid().ToString("N");
    }

    private static string? TryHash(string path)
    {
        try { return FileHasher.HashFile(path); }
        catch { return null; }
    }

    private static HashSet<string>? NormalizeSelected(IReadOnlyList<string>? selectedPaths)
    {
        if (selectedPaths == null || selectedPaths.Count == 0) return null;
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in selectedPaths)
        {
            if (string.IsNullOrWhiteSpace(p)) continue;
            set.Add(NormalizeRel(p));
        }
        return set.Count == 0 ? null : set;
    }

    private static string NormalizeRel(string p) => p.Replace('\\', '/').Trim().TrimStart('/');
}



