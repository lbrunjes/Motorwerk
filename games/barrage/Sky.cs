using System.Numerics;
using Motorwerk;

namespace Barrage;

/// <summary>
/// A calm backdrop that stays out of the way of the shells: a smooth top-to-bottom colour gradient, a very faint
/// haze from one layer of large-scale noise, and on night skies a few dim stars. It's worked out once as strips
/// (neighbouring cells in a row that come out the same colour are joined), then drawn each frame.
/// </summary>
public sealed class Sky
{
    const int Cell = 16;
    /// <summary>Colours are rounded to steps of this much, so neighbouring cells match and can be joined.</summary>
    const int Banding = 2;
    /// <summary>How far the haze can tint the gradient towards the haze colour (0 to 1). Kept low so it never looks like a shell.</summary>
    const float HazeStrength = 0.12f;

    record Palette(string Top, string Bottom, string Haze, bool Stars);

    static readonly Palette[] Palettes =
    [
        new("#3f78c0", "#a9d6f5", "#ffffff", false),  // clear day
        new("#3a2a5c", "#e6936e", "#ffd2b8", false),  // sunset
        new("#070a16", "#22304f", "#3d4f86", true),   // night
        new("#1b3328", "#78b88f", "#d4ffb8", false),  // alien world
    ];

    (RectF Rect, Color Color)[] strips = [];
    Vector2[] stars = [];

    public static Sky Generate(int seed, Vector2 screen)
    {
        var random = new Random(seed);
        var palette = Palettes[random.Next(Palettes.Length)];
        var haze = new Noise(seed);
        var top = Color.Hex(palette.Top);
        var bottom = Color.Hex(palette.Bottom);
        var hazeColor = Color.Hex(palette.Haze);
        var columns = (int)MathF.Ceiling(screen.X / Cell);
        var rows = (int)MathF.Ceiling(screen.Y / Cell);
        var strips = new List<(RectF, Color)>();
        for (var y = 0; y < rows; y++)
        {
            var baseColor = Mix(top, bottom, (float)y / rows);
            var runStart = 0;
            Color? run = null;
            for (var x = 0; x <= columns; x++)
            {
                if (x == columns)
                {
                    strips.Add((new RectF(runStart * Cell, y * Cell, (x - runStart) * Cell, Cell), run!.Value));
                    break;
                }
                var amount = Math.Clamp(haze.Sample(x * Cell / 700f, y * Cell / 260f), 0, 1) * HazeStrength;
                var color = Band(Mix(baseColor, hazeColor, amount));
                if (run is { } current && current != color)
                {
                    strips.Add((new RectF(runStart * Cell, y * Cell, (x - runStart) * Cell, Cell), current));
                    runStart = x;
                }
                run = color;
            }
        }
        return new Sky
        {
            strips = [.. strips],
            stars = palette.Stars
                ? [.. Enumerable.Range(0, 40).Select(_ => new Vector2(random.NextSingle() * screen.X, random.NextSingle() * screen.Y * 0.5f))]
                : [],
        };
    }

    static Color Mix(Color a, Color b, float t) => new(
        (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t),
        (byte)(a.B + (b.B - a.B) * t));

    static Color Band(Color c) => new(Band(c.R), Band(c.G), Band(c.B));

    static byte Band(byte v) => (byte)Math.Clamp(MathF.Round(v / (float)Banding) * Banding, 0, 255);

    public void Draw(IRenderer r)
    {
        foreach (var (rect, color) in strips)
        {
            r.FillRect(rect, color);
        }
        foreach (var star in stars)
        {
            r.FillRect(new RectF(star, new(2, 2)), Color.White with { A = 90 });
        }
    }
}
