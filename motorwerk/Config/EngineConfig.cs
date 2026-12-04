using System.Text.Json;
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
    /// <summary>Where game-owned settings live, relative to the engine folder.</summary>
    public string GameSettings { get; init; } = "game.settings.json";
    /// <summary>Overrides the bundled default font (a .ttf path, relative to the engine folder). Games can still replace it.</summary>
    public string? Font { get; init; }
    public float Deadzone { get; init; } = 0.2f;
    public bool QuitOnEscape { get; init; }

    public static EngineConfig Load(string path)
    {
        if (!File.Exists(path))
        {
            var defaults = new EngineConfig();
            defaults.Save(path);
            return defaults;
        }
        return JsonSerializer.Deserialize(File.ReadAllText(path), EngineJson.Default.EngineConfig) ?? new();
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, EngineJson.Default.EngineConfig));
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(EngineConfig))]
sealed partial class EngineJson : JsonSerializerContext;
