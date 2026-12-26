using FolderSandbox.Core.Models;

namespace FolderSandbox.Core.Services;

internal sealed class SessionStore
{
    private readonly string _root;

    public SessionStore(string? sandboxRoot = null)
    {
        _root = PathUtil.Normalize(string.IsNullOrWhiteSpace(sandboxRoot)
            ? AppConfig.DefaultSandboxStorageRoot()
            : sandboxRoot);
    }

    public string Root => _root;

    public string SessionDir(string sessionId) => Path.Combine(_root, sessionId);
    public string MetaPath(string sessionId) => Path.Combine(SessionDir(sessionId), "meta.json");
    public string ManifestPath(string sessionId) => Path.Combine(SessionDir(sessionId), "manifest.json");
    public string WorkspacePath(string sessionId) => Path.Combine(SessionDir(sessionId), "workspace");
    public string ReportPath(string sessionId) => Path.Combine(SessionDir(sessionId), "report.json");

    public static string NewSessionId()
    {
        return DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8];
    }

    public void SaveMeta(SessionMeta meta)
    {
        Directory.CreateDirectory(PathUtil.IOPath(SessionDir(meta.SessionId)));
        JsonUtil.Save(MetaPath(meta.SessionId), meta);
    }

    public void SaveManifest(Manifest manifest)
    {
        Directory.CreateDirectory(PathUtil.IOPath(SessionDir(manifest.SessionId)));
        JsonUtil.Save(ManifestPath(manifest.SessionId), manifest);
    }

    public void SaveReport(string sessionId, object report)
    {
        Directory.CreateDirectory(PathUtil.IOPath(SessionDir(sessionId)));
        JsonUtil.Save(ReportPath(sessionId), report);
    }

    public SessionMeta LoadMeta(string sessionId)
    {
        var meta = JsonUtil.Load<SessionMeta>(MetaPath(sessionId));
        if (meta == null)
            throw new FileNotFoundException($"Session not found: {sessionId}", MetaPath(sessionId));
        return meta;
    }

    public Manifest LoadManifest(string sessionId)
    {
        var manifest = JsonUtil.Load<Manifest>(ManifestPath(sessionId));
        if (manifest == null)
            throw new FileNotFoundException($"Manifest not found for session: {sessionId}", ManifestPath(sessionId));
        return manifest;
    }

    public DiffReport? LoadReport(string sessionId)
    {
        return JsonUtil.Load<DiffReport>(ReportPath(sessionId));
    }

    public bool Exists(string sessionId) => File.Exists(PathUtil.IOPath(MetaPath(sessionId)));

    public IReadOnlyList<SessionMeta> ListSessions()
    {
        var list = new List<SessionMeta>();
        var rootIo = PathUtil.IOPath(_root);
        if (!Directory.Exists(rootIo))
            return list;

        foreach (var dir in Directory.EnumerateDirectories(rootIo))
        {
            var dirNorm = UnIo(dir);
            var id = Path.GetFileName(dirNorm.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            var metaPath = Path.Combine(dirNorm, "meta.json");
            if (!File.Exists(PathUtil.IOPath(metaPath))) continue;
            try
            {
                var meta = JsonUtil.Load<SessionMeta>(metaPath);
                if (meta != null)
                {
                    if (string.IsNullOrEmpty(meta.SessionId)) meta.SessionId = id;
                    list.Add(meta);
                }
            }
            catch
            {
                // skip broken session entries
            }
        }

        list.Sort((a, b) => b.CreatedAt.CompareTo(a.CreatedAt));
        return list;
    }

    public void DeleteSession(string sessionId)
    {
        var dir = SessionDir(sessionId);
        if (Directory.Exists(PathUtil.IOPath(dir)))
        {
            ForceDeleteDirectory(dir);
        }
    }

    public static void ForceDeleteDirectory(string dir)
    {
        var io = PathUtil.IOPath(dir);
        if (!Directory.Exists(io)) return;

        // Remove read-only attributes first.
        try
        {
            foreach (var file in Directory.EnumerateFiles(io, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var attrs = File.GetAttributes(file);
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(file, attrs & ~FileAttributes.ReadOnly);
                }
                catch { /* best effort */ }
            }
            foreach (var sub in Directory.EnumerateDirectories(io, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var attrs = File.GetAttributes(sub);
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(sub, attrs & ~FileAttributes.ReadOnly);
                }
                catch { /* best effort */ }
            }
        }
        catch { /* best effort */ }

        Directory.Delete(io, recursive: true);
    }

    private static string UnIo(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            return @"\\" + path.Substring(8);
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            return path.Substring(4);
        return path;
    }
}
