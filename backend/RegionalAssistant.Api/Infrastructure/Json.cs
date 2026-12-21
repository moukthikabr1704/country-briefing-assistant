using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RegionalAssistant.Api.Infrastructure;

public static class Json
{
    /// <summary>For the wire: camelCase, one line.</summary>
    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>For files people read and diff: indented, with punctuation left unescaped.</summary>
    public static readonly JsonSerializerOptions File = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static T ReadFile<T>(string path) =>
        JsonSerializer.Deserialize<T>(System.IO.File.ReadAllText(path), File)
        ?? throw new InvalidDataException($"{path} is empty.");
}
