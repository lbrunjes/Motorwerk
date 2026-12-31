using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Motorwerk;

/// <summary>Engine settings, stored in motorwerk.json next to the engine. Created with defaults if missing.</summary>
public sealed record EngineConfig
{
    public string Title { get; init; } = "Motorwerk";
    /// <summary>Game resolution in pixels. The window letterboxes to keep this when resized.</summary>
    public int Width { get; init; } = 1280;
    public int Height { get; init; } = 720;
    public bool Fullscreen { get; init; }
    public bool VSync { get; init; } = true;
    /// <summary>The game to run: a .dll, or a .csproj to compile on the fly. Relative to the engine folder.</summary>
    public string Game { get; init; } = "game.dll";
    /// <summary>
    /// Discover mode (<c>--discover</c>, or when the game above isn't found) lists the games in the
    /// engine folder and in this folder (relative to the engine folder), one level of subfolders deep.
    /// </summary>
    public string GamesFolder { get; init; } = "games";
    /// <summary>Where game-owned settings live, relative to the game's folder.</summary>
    public string GameSettings { get; init; } = "game.settings.json";
    /// <summary>Overrides the bundled default font (a .ttf path, relative to the engine folder). Games can still replace it.</summary>
    public string? Font { get; init; }
    public float Deadzone { get; init; } = 0.2f;
    /// <summary>Discover mode checks GitHub for a newer Motorwerk release and shows a link to it. False turns it off.</summary>
    public bool CheckForUpdates { get; init; } = true;
    /// <summary>The GitHub repository ("owner/name") whose latest release the update check looks at.</summary>
    public string UpdateRepo { get; init; } = "lbrunjes/Motorwerk";
    public bool QuitOnEscape { get; init; }

    public static EngineConfig Load(string path)
    {
        if (!File.Exists(path))
        {
            var defaults = new EngineConfig();
            defaults.Save(path);
            return defaults;
        }
        // Lay the file over the defaults: generated JSON code would leave keys the file lacks
        // (e.g. ones added in a newer engine) as null/0 instead of their default values.
        var merged = JsonSerializer.SerializeToNode(new EngineConfig(), EngineJson.Default.EngineConfig)!.AsObject();
        var file = JsonNode.Parse(File.ReadAllText(path), documentOptions: new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        foreach (var (key, value) in file?.AsObject() ?? [])
            merged[merged.FirstOrDefault(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase)).Key ?? key] = value?.DeepClone();
        return merged.Deserialize(EngineJson.Default.EngineConfig) ?? new();
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, EngineJson.Default.EngineConfig));
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(EngineConfig))]
sealed partial class EngineJson : JsonSerializerContext;
