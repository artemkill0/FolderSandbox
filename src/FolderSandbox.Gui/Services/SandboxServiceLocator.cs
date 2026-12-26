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
            .FirstOrDefault(t => !t.IsAbstract && !t.IsInterface && typeof(ISandboxService).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null);

        if (implType is null)
            return null;

        try
        {
            return (ISandboxService?)Activator.CreateInstance(implType);
        }
        catch
        {
            return null;
        }
    }
}
