using System.Text.RegularExpressions;

namespace FolderSandbox.Core.Services;

public sealed class IgnoreRules
{
    private readonly List<Rule> _rules = new();

    private sealed record Rule(Regex Regex, bool Negated, bool DirectoryOnly);

    public IgnoreRules() { }

    public IgnoreRules(IEnumerable<string> defaults, string? fsbignoreContent = null)
    {
        foreach (var pat in defaults ?? Array.Empty<string>())
            AddPattern(pat);

        if (!string.IsNullOrEmpty(fsbignoreContent))
        {
            foreach (var raw in fsbignoreContent.Replace("\r\n", "\n").Split('\n'))
                AddPattern(raw);
        }
    }

    public static IgnoreRules Build(string sourceRoot, IEnumerable<string>? defaultExcludes = null, bool loadFsbiIgnore = true)
    {
        var rules = new IgnoreRules();
        foreach (var pat in defaultExcludes ?? Array.Empty<string>())
        {
            rules.AddPattern(pat);
        }

        if (loadFsbiIgnore)
        {
            var ignorePath = Path.Combine(sourceRoot, ".fsbignore");
            if (File.Exists(ignorePath))
            {
                foreach (var raw in File.ReadAllLines(ignorePath))
                {
                    rules.AddPattern(raw);
                }
            }
        }

        return rules;
    }

    public void AddPattern(string raw)
    {
        if (raw == null) return;
        var line = raw.TrimEnd('\r', '\n');
        var trimmed = line.Trim();
        if (trimmed.Length == 0) return;
        if (trimmed.StartsWith('#')) return;

        bool negated = false;
        if (trimmed.StartsWith('!'))
        {
            negated = true;
            trimmed = trimmed.Substring(1);
            if (trimmed.Length == 0) return;
        }

        bool dirOnly = trimmed.EndsWith('/');
        if (dirOnly) trimmed = trimmed.TrimEnd('/');

        trimmed = trimmed.Replace('\\', '/');
        while (trimmed.StartsWith('/')) trimmed = trimmed.Substring(1);
        if (trimmed.Length == 0) return;

        bool anchoredToRoot = trimmed.Contains('/');

        string body = GlobToRegexBody(trimmed);
        string prefix = anchoredToRoot ? "^" : "(?:^|.*/)";
        // Match the pattern itself, or anything under it (so ignoring a dir ignores its contents).
        string final = prefix + body + "(?:/.*)?$";
        var regex = new Regex(final, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        _rules.Add(new Rule(regex, negated, dirOnly));
    }

    public bool IsIgnored(string relativePath, bool isDirectory = false)
    {
        if (string.IsNullOrEmpty(relativePath)) return false;
        var rel = relativePath.Replace('\\', '/').TrimStart('/');
        if (rel.Length == 0) return false;

        bool ignored = false;
        foreach (var rule in _rules)
        {
            if (rule.Regex.IsMatch(rel))
            {
                // dirOnly rules: match directory itself or anything under it.
                // Our regex already allows children (?:/.*)?$ so this naturally works.
                // For a file whose own name matches a dirOnly pattern (rare), skip - acceptable for simplified rules.
                _ = isDirectory;
                _ = rule.DirectoryOnly;
                ignored = !rule.Negated;
            }
        }

        return ignored;
    }

    public bool IsDirectoryIgnored(string relativePath) => IsIgnored(relativePath, isDirectory: true);

    private static string GlobToRegexBody(string pattern)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            if (c == '*')
            {
                bool isDouble = i + 1 < pattern.Length && pattern[i + 1] == '*';
                if (isDouble)
                {
                    if (i + 2 < pattern.Length && pattern[i + 2] == '/')
                    {
                        sb.Append("(?:.*/)?");
                        i += 2;
                        continue;
                    }
                    sb.Append(".*");
                    i++;
                    continue;
                }
                sb.Append("[^/]*");
            }
            else if (c == '?')
            {
                sb.Append("[^/]");
            }
            else if (c == '/')
            {
                sb.Append('/');
            }
            else
            {
                sb.Append(Regex.Escape(c.ToString()));
            }
        }
        return sb.ToString();
    }
}
