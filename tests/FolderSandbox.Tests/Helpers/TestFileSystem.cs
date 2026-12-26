using System.Text;

namespace FolderSandbox.Tests.Helpers;

internal sealed class TempDirectory : IDisposable
{
    public string Path { get; }

    public TempDirectory(string? prefix = null)
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FolderSandboxTests");
        Directory.CreateDirectory(root);
        var name = (prefix ?? "case") + "_" + Guid.NewGuid().ToString("N");
        Path = System.IO.Path.Combine(root, name);
        Directory.CreateDirectory(Path);
    }

    public string File(string relativePath, string content, Encoding? encoding = null)
    {
        var full = System.IO.Path.Combine(Path, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        FileWriteAllText(full, content, encoding ?? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return full;
    }

    public string FileBytes(string relativePath, byte[] bytes)
    {
        var full = System.IO.Path.Combine(Path, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllBytes(full, bytes);
        return full;
    }

    public string Dir(string relativePath)
    {
        var full = System.IO.Path.Combine(Path, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
        Directory.CreateDirectory(full);
        return full;
    }

    public static void FileWriteAllText(string path, string content, Encoding encoding)
    {
        // Use FileStream to avoid implicit attributes surprises; deterministic for tests.
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        var bytes = encoding.GetBytes(content);
        fs.Write(bytes, 0, bytes.Length);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
        catch
        {
            // Best-effort cleanup for temp test data.
        }
    }
}

internal static class TestTree
{
    public static void CreateBasicSample(TempDirectory root)
    {
        root.File("hello.txt", "hello\n");
        root.File("nested/notes.md", "# Notes\nline\n");
        root.FileBytes("bin/data.bin", new byte[] { 0, 1, 2, 3, 4, 5, 250, 251, 252 });
    }

    public static Dictionary<string, byte[]> SnapshotFiles(string root)
    {
        var result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(root))
            return result;

        foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
        {
            var rel = System.IO.Path.GetRelativePath(root, file)
                .Replace('\\', '/');
            result[rel] = System.IO.File.ReadAllBytes(file);
        }

        return result;
    }

    public static void AssertTreesEqual(Dictionary<string, byte[]> expected, Dictionary<string, byte[]> actual)
    {
        var expectedKeys = expected.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToArray();
        var actualKeys = actual.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToArray();
        Xunit.Assert.Equal(expectedKeys, actualKeys);

        foreach (var key in expectedKeys)
        {
            Xunit.Assert.True(expected[key].SequenceEqual(actual[key]), $"File content mismatch: {key}");
        }
    }
}
