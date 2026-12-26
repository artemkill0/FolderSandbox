using System.Text.Json;
using System.Text.Json.Serialization;

namespace FolderSandbox.Core.Services;

internal static class JsonUtil
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static void Save<T>(string path, T value)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(PathUtil.IOPath(dir));

        var tmp = path + ".tmp." + Guid.NewGuid().ToString("N");
        var json = JsonSerializer.Serialize(value, Options);
        File.WriteAllText(PathUtil.IOPath(tmp), json, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(PathUtil.IOPath(tmp), PathUtil.IOPath(path), overwrite: true);
    }

    public static T? Load<T>(string path)
    {
        var io = PathUtil.IOPath(path);
        if (!File.Exists(io)) return default;
        var json = File.ReadAllText(io);
        return JsonSerializer.Deserialize<T>(json, Options);
    }
}
