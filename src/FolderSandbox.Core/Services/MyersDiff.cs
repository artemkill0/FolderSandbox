using System.Text;

namespace FolderSandbox.Core.Services;

internal enum DiffOpKind { Equal, Delete, Insert }

internal readonly record struct DiffOp(DiffOpKind Kind, string Line);

internal static class MyersDiff
{
    public static string UnifiedDiff(string[] oldLines, string[] newLines, string oldName, string newName, int context = 3, int maxOutputLines = 2000)
    {
        var ops = Compute(oldLines, newLines);
        return RenderUnified(ops, oldName, newName, context, maxOutputLines);
    }

    public static List<DiffOp> Compute(string[] a, string[] b)
    {
        int n = a.Length;
        int m = b.Length;

        if (n == 0 && m == 0) return new List<DiffOp>();
        if (n == 0) return b.Select(l => new DiffOp(DiffOpKind.Insert, l)).ToList();
        if (m == 0) return a.Select(l => new DiffOp(DiffOpKind.Delete, l)).ToList();

        // Safety cap for very large inputs (O((n+m)*d) memory/time).
        // Fall back to a coarse diff when too large.
        long total = (long)n + m;
        if (total > 4000)
        {
            return CoarseDiff(a, b);
        }

        int max = n + m;
        var v = new int[2 * max + 1];
        var trace = new List<int[]>();

        // Initial point: k=1 => x=0
        SetV(v, 1, max, 0);

        int finalD = 0;
        bool finished = false;

        for (int d = 0; d <= max; d++)
        {
            var vSnapshot = (int[])v.Clone();
            trace.Add(vSnapshot);

            for (int k = -d; k <= d; k += 2)
            {
                int x;
                if (k == -d || (k != d && V(v, k - 1, max) < V(v, k + 1, max)))
                {
                    x = V(v, k + 1, max); // down (insert)
                }
                else
                {
                    x = V(v, k - 1, max) + 1; // right (delete)
                }
                int y = x - k;

                while (x < n && y < m && string.Equals(a[x], b[y], StringComparison.Ordinal))
                {
                    x++;
                    y++;
                }

                SetV(v, k, max, x);

                if (x >= n && y >= m)
                {
                    finalD = d;
                    finished = true;
                    break;
                }
            }

            if (finished) break;
            finalD = d;
        }

        return Backtrack(trace, a, b, finalD, max);
    }

    private static List<DiffOp> CoarseDiff(string[] a, string[] b)
    {
        // Simple fallback: common prefix/suffix, middle as delete+insert.
        int prefix = 0;
        while (prefix < a.Length && prefix < b.Length && string.Equals(a[prefix], b[prefix], StringComparison.Ordinal))
            prefix++;

        int suffix = 0;
        while (suffix < (a.Length - prefix) && suffix < (b.Length - prefix)
            && string.Equals(a[a.Length - 1 - suffix], b[b.Length - 1 - suffix], StringComparison.Ordinal))
            suffix++;

        var ops = new List<DiffOp>(a.Length + b.Length);
        for (int i = 0; i < prefix; i++) ops.Add(new DiffOp(DiffOpKind.Equal, a[i]));
        for (int i = prefix; i < a.Length - suffix; i++) ops.Add(new DiffOp(DiffOpKind.Delete, a[i]));
        for (int i = prefix; i < b.Length - suffix; i++) ops.Add(new DiffOp(DiffOpKind.Insert, b[i]));
        for (int i = a.Length - suffix; i < a.Length; i++) ops.Add(new DiffOp(DiffOpKind.Equal, a[i]));
        return ops;
    }

    private static List<DiffOp> Backtrack(List<int[]> trace, string[] a, string[] b, int d, int max)
    {
        var result = new List<DiffOp>();
        int x = a.Length;
        int y = b.Length;

        for (int depth = d; depth > 0; depth--)
        {
            var vPrev = trace[depth];
            int k = x - y;

            int prevK;
            if (k == -depth || (k != depth && V(vPrev, k - 1, max) < V(vPrev, k + 1, max)))
            {
                prevK = k + 1;
            }
            else
            {
                prevK = k - 1;
            }

            int prevX = V(vPrev, prevK, max);
            int prevY = prevX - prevK;

            while (x > prevX && y > prevY)
            {
                result.Add(new DiffOp(DiffOpKind.Equal, a[x - 1]));
                x--;
                y--;
            }

            if (x == prevX)
            {
                // insertion
                if (y <= 0 || y - 1 >= b.Length) { /* defensive */ }
                else
                {
                    result.Add(new DiffOp(DiffOpKind.Insert, b[y - 1]));
                }
                if (y > 0) y--;
            }
            else
            {
                // deletion
                if (x > 0)
                {
                    result.Add(new DiffOp(DiffOpKind.Delete, a[x - 1]));
                    x--;
                }
            }
        }

        // depth == 0: only diagonal moves remain back to (0,0)
        while (x > 0 && y > 0)
        {
            result.Add(new DiffOp(DiffOpKind.Equal, a[x - 1]));
            x--;
            y--;
        }
        // If not at origin (shouldn't happen), drain.
        while (x > 0) { result.Add(new DiffOp(DiffOpKind.Delete, a[x - 1])); x--; }
        while (y > 0) { result.Add(new DiffOp(DiffOpKind.Insert, b[y - 1])); y--; }

        result.Reverse();
        return result;
    }

    private static string RenderUnified(List<DiffOp> ops, string oldName, string newName, int context, int maxOutputLines)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"--- {oldName}");
        sb.AppendLine($"+++ {newName}");

        var changes = new List<int>();
        for (int i = 0; i < ops.Count; i++)
        {
            if (ops[i].Kind != DiffOpKind.Equal) changes.Add(i);
        }
        if (changes.Count == 0)
        {
            return sb.ToString().TrimEnd();
        }

        int iOp = 0;
        int oldLine = 1;
        int newLine = 1;
        int emitted = 0;
        bool truncated = false;

        int idx = 0;
        while (idx < changes.Count)
        {
            int hunkEndChange = idx;
            while (hunkEndChange + 1 < changes.Count && changes[hunkEndChange + 1] - changes[hunkEndChange] <= 2 * context)
            {
                hunkEndChange++;
            }

            int start = Math.Max(0, changes[idx] - context);
            int end = Math.Min(ops.Count - 1, changes[hunkEndChange] + context);

            int startOld = oldLine + CountOld(ops, iOp, start);
            int startNew = newLine + CountNew(ops, iOp, start);

            int countOld = CountOld(ops, start, end + 1);
            int countNew = CountNew(ops, start, end + 1);

            sb.AppendLine($"@@ -{startOld},{countOld} +{startNew},{countNew} @@");
            for (int j = start; j <= end; j++)
            {
                var op = ops[j];
                switch (op.Kind)
                {
                    case DiffOpKind.Equal:
                        sb.AppendLine(" " + op.Line);
                        break;
                    case DiffOpKind.Delete:
                        sb.AppendLine("-" + op.Line);
                        break;
                    case DiffOpKind.Insert:
                        sb.AppendLine("+" + op.Line);
                        break;
                }
                emitted++;
                if (emitted >= maxOutputLines)
                {
                    truncated = true;
                    break;
                }
            }

            oldLine += CountOld(ops, iOp, end + 1);
            newLine += CountNew(ops, iOp, end + 1);
            iOp = end + 1;

            if (truncated)
            {
                sb.AppendLine("... (diff truncated)");
                break;
            }

            idx = hunkEndChange + 1;
        }

        return sb.ToString().TrimEnd();
    }

    private static int CountOld(List<DiffOp> ops, int from, int toExclusive)
    {
        int c = 0;
        int start = Math.Max(0, from);
        int end = Math.Min(toExclusive, ops.Count);
        for (int i = start; i < end; i++)
            if (ops[i].Kind != DiffOpKind.Insert) c++;
        return c;
    }

    private static int CountNew(List<DiffOp> ops, int from, int toExclusive)
    {
        int c = 0;
        int start = Math.Max(0, from);
        int end = Math.Min(toExclusive, ops.Count);
        for (int i = start; i < end; i++)
            if (ops[i].Kind != DiffOpKind.Delete) c++;
        return c;
    }

    private static int V(int[] v, int k, int max) => v[k + max];
    private static void SetV(int[] v, int k, int max, int value) => v[k + max] = value;
}
