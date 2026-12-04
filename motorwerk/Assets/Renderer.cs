using System.Numerics;

namespace Motorwerk;

/// <summary>A loaded image. Handle is owned by the renderer.</summary>
public sealed record Texture(nint Handle, int Width, int Height);

/// <summary>A TrueType font file; the renderer opens it at whatever sizes are drawn.</summary>
public sealed record Font(string Path)
{
    /// <summary>Sarasa Gothic, shipped with the engine in fonts/ (SIL Open Font License, see THIRD-PARTY-NOTICES.md).</summary>
    public static Font BuiltIn { get; } = new(System.IO.Path.Combine(AppContext.BaseDirectory, "fonts", "SarasaGothicSC-Regular.ttf"));
}

/// <summary>
/// What games draw with. The SDL host implements it; tests use a fake.
/// </summary>
public interface IRenderer
{
    /// <summary>Used whenever text is drawn without a font. Null means the built-in pixel font.</summary>
    Font? DefaultFont { get; set; }
    void Clear(Color color);
    void FillRect(RectF rect, Color color);
    void StrokeRect(RectF rect, Color color);
    void DrawTexture(Texture texture, RectF? source, RectF dest, float rotation = 0, bool flipX = false);
    void DrawText(string text, Vector2 position, Color color, float size = 16, Font? font = null);
    Vector2 MeasureText(string text, float size = 16, Font? font = null);
    Texture LoadTexture(string path);
}
