using FolderSandbox.Core.Models;
using FolderSandbox.Core.Services;

namespace FolderSandbox.Gui.Services;

public static class SandboxServiceLocator
{
    private static readonly Lazy<ISandboxService?> _service = new(Resolve);

    public static ISandboxService? TryGet() => _service.Value;

    public static ISandboxService GetOrThrow()
        => _service.Value ?? throw new InvalidOperationException(
            "No ISandboxService implementation was found in FolderSandbox.Core. " +
            "Build the solution with a Core service implementation (e.g. SandboxService) to enable sandbox operations.");

    private static ISandboxService? Resolve()
    {
        var asm = typeof(ISandboxService).Assembly;
        var implType = asm.GetTypes()
            .FirstOrDefault(t => !t.IsAbstract && !t.IsInterface && typeof(ISandboxService).IsAssignableFrom(t));

        if (implType is null)
            return null;

        try
        {
            var ctor = implType.GetConstructor(Type.EmptyTypes);
            if (ctor is not null)
                return (ISandboxService?)Activator.CreateInstance(implType);

            // Support constructors where all parameters are optional (e.g. AppConfig? config = null)
            var optionalCtor = implType.GetConstructors()
                .FirstOrDefault(c => c.GetParameters().All(p => p.HasDefaultValue));
            if (optionalCtor is not null)
            {
                var args = optionalCtor.GetParameters().Select(p => p.DefaultValue).ToArray();
                return (ISandboxService?)optionalCtor.Invoke(args);
            }

            return null;
        }
        catch
        {
            return null;
        }
    }
}
