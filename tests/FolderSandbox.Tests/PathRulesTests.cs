using FolderSandbox.Core.Services;
using FolderSandbox.Tests.Helpers;

namespace FolderSandbox.Tests;

public class PathRulesTests
{
    [Fact]
    public void NormalizeFullPath_TrimsAndReturnsFullPath()
    {
        using var temp = new TempDirectory();
        var input = "  " + temp.Path + "  ";

        var normalized = PathRules.NormalizeFullPath(input);

        Assert.Equal(Path.GetFullPath(temp.Path), normalized);
    }

    [Fact]
    public void NormalizeFullPath_RejectsEmpty()
    {
        Assert.Throws<ArgumentException>(() => PathRules.NormalizeFullPath(""));
        Assert.Throws<ArgumentException>(() => PathRules.NormalizeFullPath("   "));
    }

    [Fact]
    public void NormalizeFullPath_PreservesUnicodeAndSpaces()
    {
        using var temp = new TempDirectory();
        var unicodeDir = Path.Combine(temp.Path, "OneDrive - Пользователь", "Проект номер 1");
        Directory.CreateDirectory(unicodeDir);

        var normalized = PathRules.NormalizeFullPath(unicodeDir + Path.DirectorySeparatorChar);

        Assert.Equal(Path.GetFullPath(unicodeDir + Path.DirectorySeparatorChar), normalized);
        Assert.Contains("Пользователь", normalized);
        Assert.Contains("Проект номер 1", normalized);
    }

    [Fact]
    public void EnsureDirectory_CreatesNestedDirectory()
    {
        using var temp = new TempDirectory();
        var nested = Path.Combine(temp.Path, "a", "b", "c");

        Assert.False(Directory.Exists(nested));
        PathRules.EnsureDirectory(nested);

        Assert.True(Directory.Exists(nested));
    }
}
