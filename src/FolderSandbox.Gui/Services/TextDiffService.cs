using System.IO;
using System.Linq;
using System.Text;

namespace FolderSandbox.Gui.Services;

public enum DiffLineKind { Context, Added, Removed, Header }

public sealed record DiffLine(DiffLineKind Kind, string Text);

public static class TextDiffService
{
    private const int MaxBytes = 1024 * 1024; // 1 MB per side for detail view
    private const int MaxLines = 4000;

    public static async Task<IReadOnlyList<DiffLine>> BuildDiffAsync(string? leftPath, string? rightPath, CancellationToken ct = default)
    {
        var left = await ReadLinesAsync(leftPath, ct).ConfigureAwait(false);
        var right = await ReadLinesAsync(rightPath, ct).ConfigureAwait(false);

        if (left.TooLarge || right.TooLarge)
        {
            return new List<DiffLine>
            {
                new(DiffLineKind.Header, "[File too large for inline text diff; showing metadata only.]")
            };
        }

        return DiffLines(left.Lines, right.Lines, left.Label, right.Label);
    }

    private sealed record ReadResult(string[] Lines, bool TooLarge, string Label);

    private static async Task<ReadResult> ReadLinesAsync(string? path, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new ReadResult(Array.Empty<string>(), false, "(none)");

        if (!File.Exists(path))
            return new ReadResult(Array.Empty<string>(), false, path + " (missing)");

        var fi = new FileInfo(path);
        if (fi.Length > MaxBytes)
            return new ReadResult(Array.Empty<string>(), true, path);

        // Read as UTF-8 with BOM detection; fall back to replacement chars.
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var text = await reader.ReadToEndAsync(ct).ConfigureAwait(false);
        // Normalize line endings for diffing.
        var lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
        if (lines.Length > MaxLines)
        {
            var trimmed = lines.Take(MaxLines).ToArray();
            return new ReadResult(trimmed, false, path);
        }
        return new ReadResult(lines, false, path);
    }

    public static IReadOnlyList<DiffLine> DiffLines(string[] left, string[] right, string leftLabel, string rightLabel)
    {
        var result = new List<DiffLine>
        {
            new(DiffLineKind.Header, $"--- {leftLabel}"),
            new(DiffLineKind.Header, $"+++ {rightLabel}")
        };

        // Simple LCS-based diff. O(n*m) is fine for capped inputs.
        int n = left.Length;
        int m = right.Length;

        // For very large inputs, fall back to a coarse diff.
        if ((long)n * m > 4_000_000)
        {
            result.Add(new(DiffLineKind.Header, "[Diff too large; showing side-by-side summary only.]"));
            foreach (var l in left.Take(200)) result.Add(new DiffLine(DiffLineKind.Removed, l));
            if (n > 200) result.Add(new DiffLine(DiffLineKind.Header, $"... ({n - 200} more lines omitted)"));
            foreach (var r in right.Take(200)) result.Add(new DiffLine(DiffLineKind.Added, r));
            if (m > 200) result.Add(new DiffLine(DiffLineKind.Header, $"... ({m - 200} more lines omitted)"));
            return result;
        }

        var lcs = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
        {
            for (int j = m - 1; j >= 0; j--)
            {
                if (string.Equals(left[i], right[j], StringComparison.Ordinal))
                    lcs[i, j] = lcs[i + 1, j + 1] + 1;
                else
                    lcs[i, j] = Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        int a = 0, b = 0;
        while (a < n && b < m)
        {
            if (string.Equals(left[a], right[b], StringComparison.Ordinal))
            {
                result.Add(new DiffLine(DiffLineKind.Context, left[a]));
                a++; b++;
            }
            else if (lcs[a + 1, b] >= lcs[a, b + 1])
            {
                result.Add(new DiffLine(DiffLineKind.Removed, left[a]));
                a++;
            }
            else
            {
                result.Add(new DiffLine(DiffLineKind.Added, right[b]));
                b++;
            }
        }
        while (a < n) { result.Add(new DiffLine(DiffLineKind.Removed, left[a])); a++; }
        while (b < m) { result.Add(new DiffLine(DiffLineKind.Added, right[b])); b++; }

        return result;
    }
}
