using System.Text.Json;
using System.Text.Json.Nodes;

namespace Motorwerk;

/// <summary>
/// Free-form settings owned by the game (volume, player name, key bindings...),
/// stored as JSON. Call <see cref="Save"/> to write changes.
/// </summary>
public sealed class GameSettings(string path, JsonObject data)
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public string Path => path;
    public JsonObject Data => data;

    public static GameSettings Load(string path) =>
        new(path, File.Exists(path)
            ? JsonNode.Parse(File.ReadAllText(path), documentOptions: new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject ?? []
            : []);

    /// <summary>Reads a value, or returns the fallback if it is missing or the wrong type.</summary>
    public T Get<T>(string key, T fallback)
    {
        try { return data[key] is { } node ? node.Deserialize<T>(Options) ?? fallback : fallback; }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { return fallback; }
    }

    public void Set<T>(string key, T value) => data[key] = JsonSerializer.SerializeToNode(value, Options);

    public void Save() => File.WriteAllText(path, data.ToJsonString(Options));
}
