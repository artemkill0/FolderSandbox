using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace FolderSandbox.Gui.Services;

public sealed record UpdateCheckResult(
    string CurrentVersion,
    string LatestVersion,
    string ReleaseUrl,
    bool UpdateAvailable);

public static class UpdateChecker
{
    private const string LatestReleaseApi = "https://api.github.com/repos/artemkill0/FolderSandbox/releases/latest";
    private const string ReleasesPage = "https://github.com/artemkill0/FolderSandbox/releases/latest";

    public static string GetCurrentVersion()
    {
        var asm = typeof(UpdateChecker).Assembly;
        var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            // informational may contain +metadata; take the version part
            var v = info.Split('+', 2)[0].Trim();
            // remove suffix like -portable
            var dash = v.IndexOf('-');
            if (dash > 0) v = v[..dash];
            if (!string.IsNullOrWhiteSpace(v)) return v;
        }

        var ver = asm.GetName().Version;
        if (ver is null) return "0.0.0";
        return ver.Build >= 0 ? $"{ver.Major}.{ver.Minor}.{ver.Build}" : $"{ver.Major}.{ver.Minor}.0";
    }

    public static async Task<UpdateCheckResult?> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var http = new HttpClient();
            http.Timeout = TimeSpan.FromSeconds(6);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("FolderSandbox-UpdateCheck/" + GetCurrentVersion());
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

            using var resp = await http.GetAsync(LatestReleaseApi, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;

            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;

            var tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() : null;
            var url = root.TryGetProperty("html_url", out var urlEl) ? urlEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(tag)) return null;

            var latest = NormalizeVersion(tag);
            var current = NormalizeVersion(GetCurrentVersion());
            var updateAvailable = IsNewer(latest, current);

            return new UpdateCheckResult(
                CurrentVersion: current,
                LatestVersion: latest,
                ReleaseUrl: string.IsNullOrWhiteSpace(url) ? ReleasesPage : url,
                UpdateAvailable: updateAvailable);
        }
        catch
        {
            // Offline / timeout / parse error: silent by design.
            return null;
        }
    }

    public static void OpenReleasePage(string? url)
    {
        var target = string.IsNullOrWhiteSpace(url) ? ReleasesPage : url;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = target,
                UseShellExecute = true
            });
        }
        catch
        {
            // ignore
        }
    }

    internal static string NormalizeVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "0.0.0";
        var v = value.Trim();
        if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) v = v[1..];
        var dash = v.IndexOf('-');
        if (dash > 0) v = v[..dash];
        var plus = v.IndexOf('+');
        if (plus > 0) v = v[..plus];
        return Version.TryParse(v, out var parsed)
            ? $"{Math.Max(0, parsed.Major)}.{Math.Max(0, parsed.Minor)}.{Math.Max(0, parsed.Build)}"
            : "0.0.0";
    }

    internal static bool IsNewer(string latest, string current)
    {
        if (!Version.TryParse(NormalizeVersion(latest), out var l)) return false;
        if (!Version.TryParse(NormalizeVersion(current), out var c)) return false;
        return l > c;
    }
}
