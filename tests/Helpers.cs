using System.Numerics;
using Motorwerk;

namespace tests;

/// <summary>Records draw calls instead of drawing; text is 10px per character.</summary>
sealed class FakeRenderer : IRenderer
{
    public List<string> Calls { get; } = [];
    public Font? DefaultFont { get; set; }
    public void Clear(Color color) => Calls.Add($"clear {color}");
    public void FillRect(RectF rect, Color color) => Calls.Add($"fill {rect}");
    public void StrokeRect(RectF rect, Color color) => Calls.Add($"stroke {rect}");
    public void DrawTexture(Texture t, RectF? source, RectF dest, float rotation = 0, bool flipX = false) => Calls.Add($"texture {source} -> {dest}");
    public void DrawText(string text, Vector2 position, Color color, float size = 16, Font? font = null) => Calls.Add($"text {text}");
    public Vector2 MeasureText(string text, float size = 16, Font? font = null) => new(text.Length * 10, size);
    public List<(string Name, byte[] Data)> Loaded { get; } = [];
    /// <summary>The size every loaded texture claims to be.</summary>
    public (int Width, int Height) TextureSize { get; set; } = (64, 32);
    public Texture LoadTexture(byte[] data, string name)
    {
        Loaded.Add((name, data));
        return new(Loaded.Count, TextureSize.Width, TextureSize.Height);
    }
}

/// <summary>A per-test temp folder that is deleted afterwards.</summary>
sealed class TempDir : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("motorwerk-tests-").FullName;
    public string File(string name) => System.IO.Path.Combine(Path, name);
    public void Dispose() => Directory.Delete(Path, recursive: true);
}

static class TestEngine
{
    public static Engine Create(TempDir dir, FakeRenderer? renderer = null)
    {
        renderer ??= new FakeRenderer();
        return new Engine(new EngineConfig(), renderer, new Assets(dir.Path, null, renderer),
            GameSettings.Load(dir.File("game.settings.json")), new SaveStore(dir.File("saves")));
    }
}
