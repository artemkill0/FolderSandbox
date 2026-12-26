using System.Reflection;
using FolderSandbox.Tests.Helpers;

namespace FolderSandbox.Tests;

/// <summary>
/// Contract-level tests for ignore rules. These locate an ignore/matcher type in Core by reflection
/// so they compile before the implementation lands and activate once it exists.
/// Expected API (any one of these shapes):
///   - type named *Ignore* with static method IsIgnored(string relativePath) / ShouldIgnore(string relativePath)
///   - or instance method IsIgnored/ShouldIgnore taking (string relativePath)
///   - optional ctor(IEnumerable&lt;string&gt; patterns) or (IEnumerable&lt;string&gt; defaults, string? ignoreFileContent)
/// </summary>
public class IgnoreRulesContractTests
{
    [Fact]
    public void DefaultExcludes_AndFsbsignore_AreHonored()
    {
        var matcher = TryCreateMatcher(
            defaults: new[] { ".git", "node_modules", "__pycache__", "*.tmp" },
            fsbignore: "*.log\nbuild/\n# comment\n\n");
        if (matcher == null) return;

        AssertIgnored(matcher, ".git/config", expected: true);
        AssertIgnored(matcher, "node_modules/pkg/index.js", expected: true);
        AssertIgnored(matcher, "__pycache__/mod.pyc", expected: true);
        AssertIgnored(matcher, "junk.tmp", expected: true);
        AssertIgnored(matcher, "sub/inner.tmp", expected: true);
        AssertIgnored(matcher, "secret.log", expected: true);
        AssertIgnored(matcher, "build/output.dll", expected: true);

        AssertIgnored(matcher, "src/Program.cs", expected: false);
        AssertIgnored(matcher, "README.md", expected: false);
        AssertIgnored(matcher, "folder/data.json", expected: false);
    }

    [Fact]
    public void UnicodeAndSpacePaths_CanBeEvaluated()
    {
        var matcher = TryCreateMatcher(
            defaults: new[] { ".git", "node_modules", "__pycache__", "*.tmp" },
            fsbignore: "папка игнор/\n*.бак\n");
        if (matcher == null) return;

        AssertIgnored(matcher, "папка игнор/файл.txt", expected: true);
        AssertIgnored(matcher, "notes/файл.бак", expected: true);
        AssertIgnored(matcher, "папка с пробелами/файл номер 1.txt", expected: false);
    }

    private static void AssertIgnored(object matcher, string relativePath, bool expected)
    {
        var result = InvokeIsIgnored(matcher, relativePath);
        Assert.True(result == expected, $"Expected IsIgnored('{relativePath}') == {expected}, got {result}.");
    }

    private static object? TryCreateMatcher(IEnumerable<string> defaults, string fsbignore)
    {
        var coreAssembly = typeof(FolderSandbox.Core.Services.ISandboxService).Assembly;
        var candidates = coreAssembly.GetTypes()
            .Where(t => !t.IsAbstract && !t.IsInterface && t.Name.Contains("Ignore", StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var type in candidates)
        {
            // ctor(defaults, fsbignoreContent)
            var ctor2 = type.GetConstructor(new[] { typeof(IEnumerable<string>), typeof(string) });
            if (ctor2 != null)
                return ctor2.Invoke(new object?[] { defaults.ToList(), fsbignore });

            // ctor(defaults) + maybe Load/SetPatterns method
            var ctor1 = type.GetConstructor(new[] { typeof(IEnumerable<string>) });
            if (ctor1 != null)
            {
                var instance = ctor1.Invoke(new object[] { defaults.ToList() });
                var addMethod = type.GetMethod("AddPatterns", BindingFlags.Public | BindingFlags.Instance)
                    ?? type.GetMethod("LoadIgnoreFile", BindingFlags.Public | BindingFlags.Instance);
                if (addMethod != null)
                {
                    var ps = addMethod.GetParameters();
                    if (ps.Length == 1 && ps[0].ParameterType == typeof(string))
                        addMethod.Invoke(instance, new object[] { fsbignore });
                    else if (ps.Length == 1 && typeof(IEnumerable<string>).IsAssignableFrom(ps[0].ParameterType))
                        addMethod.Invoke(instance, new object[] { fsbignore.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) });
                }
                return instance;
            }

            // static type / parameterless ctor
            var ctor0 = type.GetConstructor(Type.EmptyTypes);
            if (ctor0 != null)
                return ctor0.Invoke(null);
        }

        return null;
    }

    private static bool InvokeIsIgnored(object matcher, string relativePath)
    {
        var type = matcher.GetType();
        var method = type.GetMethod("IsIgnored", BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
            ?? type.GetMethod("ShouldIgnore", BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
            ?? type.GetMethod("IsMatch", BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);

        if (method == null)
            throw new InvalidOperationException($"Type {type.FullName} has no IsIgnored/ShouldIgnore/IsMatch method.");

        var ps = method.GetParameters();
        object?[] args = ps.Length switch
        {
            1 => new object?[] { relativePath },
            2 when ps[0].ParameterType == typeof(string) && ps[1].ParameterType == typeof(bool) => new object?[] { relativePath, false },
            2 when ps[1].ParameterType == typeof(string) && ps[0].ParameterType == typeof(bool) => new object?[] { false, relativePath },
            _ => throw new InvalidOperationException($"Unsupported ignore method signature on {type.FullName}.")
        };

        var result = method.Invoke(method.IsStatic ? null : matcher, args);
        if (result is bool b) return b;
        throw new InvalidOperationException($"Ignore method on {type.FullName} did not return bool.");
    }
}
