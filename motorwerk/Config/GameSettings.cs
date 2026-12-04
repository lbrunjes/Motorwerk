using System.Text.Json;
using System.Text.Json.Nodes;

namespace Motorwerk;

/// <summary>
/// Free-form settings owned by the game (volume, player name, key bindings...), stored as JSON in
/// game.settings.json. Call <see cref="Save"/> to write changes. Keys that file doesn't have come from
/// the game's config.json (in the root of its zip), which holds the game's defaults.
/// </summary>
public sealed class GameSettings(string path, JsonObject data, JsonObject? defaults = null)
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public string Path => path;
    public JsonObject Data => data;

    /// <summary>The game's defaults from its config.json (empty if it has none). Never saved over.</summary>
    public JsonObject Defaults { get; } = defaults ?? [];

    public static GameSettings Load(string path, string? defaultsJson = null) =>
        new(path,
            File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path), documentOptions: Lenient) as JsonObject ?? [] : [],
            defaultsJson is null ? null : JsonNode.Parse(defaultsJson, documentOptions: Lenient) as JsonObject);

    /// <summary>Reads a value: the player's, else the game's default, else the fallback (also if it's the wrong type).</summary>
    public T Get<T>(string key, T fallback)
    {
        try { return (data[key] ?? Defaults[key]) is { } node ? node.Deserialize<T>(Options) ?? fallback : fallback; }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { return fallback; }
    }

    public void Set<T>(string key, T value) => data[key] = JsonSerializer.SerializeToNode(value, Options);

    public void Save() => File.WriteAllText(path, data.ToJsonString(Options));
}
