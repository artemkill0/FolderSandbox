using System.Reflection;
using FolderSandbox.Core.Models;
using FolderSandbox.Core.Services;

namespace FolderSandbox.Tests.Helpers;

/// <summary>
/// Creates an ISandboxService implementation from Core via reflection.
/// This keeps integration tests compilable before the concrete service exists
/// and runnable once a concrete ISandboxService is added.
/// </summary>
internal static class SandboxServiceFactory
{
    public static ISandboxService Create(AppConfig? config = null)
    {
        var coreAssembly = typeof(ISandboxService).Assembly;
        var candidates = coreAssembly.GetTypes()
            .Where(t => !t.IsAbstract && !t.IsInterface && typeof(ISandboxService).IsAssignableFrom(t))
            .OrderBy(t => t.Name)
            .ToList();

        if (candidates.Count == 0)
            throw new InvalidOperationException(
                "No ISandboxService implementation found in FolderSandbox.Core. " +
                "Add a concrete service (e.g. SandboxService) to run integration tests.");

        var implType = candidates.First();

        // Prefer ctor(AppConfig)
        if (config != null)
        {
            var cfgCtor = implType.GetConstructor(new[] { typeof(AppConfig) });
            if (cfgCtor != null)
                return (ISandboxService)cfgCtor.Invoke(new object[] { config });
        }

        // Parameterless ctor
        var defaultCtor = implType.GetConstructor(Type.EmptyTypes);
        if (defaultCtor != null)
            return (ISandboxService)defaultCtor.Invoke(null);

        // Ctor with single optional/nullable-like arg: try passing config or null
        var ctors = implType.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        foreach (var ctor in ctors.OrderBy(c => c.GetParameters().Length))
        {
            var ps = ctor.GetParameters();
            if (ps.Length == 1 && ps[0].ParameterType == typeof(AppConfig))
                return (ISandboxService)ctor.Invoke(new object?[] { config });

            if (ps.All(p => p.HasDefaultValue))
            {
                var args = ps.Select(p => p.DefaultValue).ToArray();
                // Replace AppConfig default with our config when possible.
                for (int i = 0; i < ps.Length; i++)
                {
                    if (ps[i].ParameterType == typeof(AppConfig) && config != null)
                        args[i] = config;
                }
                return (ISandboxService)ctor.Invoke(args);
            }
        }

        throw new InvalidOperationException(
            $"Found ISandboxService implementation '{implType.FullName}' but no supported constructor. " +
            "Support parameterless or (AppConfig) constructor for tests.");
    }

    public static bool IsImplementationAvailable()
    {
        var coreAssembly = typeof(ISandboxService).Assembly;
        return coreAssembly.GetTypes().Any(t => !t.IsAbstract && !t.IsInterface && typeof(ISandboxService).IsAssignableFrom(t));
    }

    public static AppConfig CreateIsolatedConfig(TempDirectory tempRoot)
    {
        // Keep sandbox storage isolated under the test temp root.
        // The implementation may also read/write config files; tests should not rely on real %APPDATA%.
        return new AppConfig
        {
            SandboxStorageRoot = System.IO.Path.Combine(tempRoot.Path, "sandboxes"),
            CleanupDays = 14,
            MinFreeSpaceMb = 0,
            DefaultExcludes = new List<string> { ".git", "node_modules", "__pycache__", "*.tmp" }
        };
    }
}
