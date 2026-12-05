using System.Numerics;
using Motorwerk;

namespace Slash;

/// <summary>The colours of one background look.</summary>
record Theme(string Name, Color SkyTop, Color SkyBottom, Color Far, Color Mid, Color Near, bool Stars, bool Clouds, bool Ceiling);

/// <summary>
/// Scenery behind a level: a sky, then three ridges of hills made from noise that scroll slower the further away they
/// are. Everything comes from a seed made from the level's name, so each level looks different, and the same level
/// always looks the same.
/// </summary>
sealed class Scenery
{
    public static readonly Theme[] Themes =
    [
        new("Day", Color.Hex("#5aa9e6"), Color.Hex("#c6e6ff"), Color.Hex("#8fb3cf"), Color.Hex("#5f9e6e"), Color.Hex("#3d7a4f"), false, true, false),
        new("Sunset", Color.Hex("#2b1e4a"), Color.Hex("#ff8c5a"), Color.Hex("#8a4f7d"), Color.Hex("#5b3462"), Color.Hex("#3a2347"), false, true, false),
        new("Night", Color.Hex("#070b1f"), Color.Hex("#1f2a55"), Color.Hex("#26335e"), Color.Hex("#1b2548"), Color.Hex("#121a36"), true, false, false),
        new("Cave", Color.Hex("#0f0d12"), Color.Hex("#2a2330"), Color.Hex("#3a3140"), Color.Hex("#2c2532"), Color.Hex("#201a26"), false, false, true),
    ];

    /// <summary>The choices shown in the editor: Auto (picked from the name) and then every theme.</summary>
    public static readonly string[] ThemeNames = ["Auto", .. Themes.Select(t => t.Name)];

    // How far back each ridge is: scroll speed (1 = moves with the level), height and bumpiness.
    static readonly (float Parallax, float Base, float Height, float Scale, float Color)[] Ridges =
        [(0.15f, 300, 220, 0.0025f, 0), (0.35f, 200, 150, 0.004f, 1), (0.6f, 110, 90, 0.007f, 2)];
    const float Strip = 8; // width of the columns the ridges are drawn with

    readonly Noise[] noise;
    readonly List<(Vector2 At, float Size)> stars = [];
    readonly List<(Vector2 At, float Width)> clouds = [];

    public Theme Theme { get; }

    public Scenery(string levelName, string theme)
    {
        var seed = Seed(levelName);
        Theme = Themes.FirstOrDefault(t => t.Name == theme) ?? Themes[(int)((uint)seed % Themes.Length)];
        noise = [new(seed), new(seed + 1), new(seed + 2), new(seed + 3)];
        var random = new Random(seed);
        for (var i = 0; i < 90; i++)
        {
            stars.Add((new(random.NextSingle() * 3000, random.NextSingle() * 420), random.Next(1, 4)));
        }
        for (var i = 0; i < 14; i++)
        {
            clouds.Add((new(random.NextSingle() * 4000, 50 + random.NextSingle() * 220), 80 + random.NextSingle() * 140));
        }
    }

    /// <summary>
    /// A seed from text that is the same on every run and every computer (string.GetHashCode changes each run).
    /// This is the FNV-1a hash.
    /// </summary>
    public static int Seed(string text)
    {
        var hash = 2166136261;
        foreach (var c in text.Trim().ToLowerInvariant())
        {
            hash = (hash ^ c) * 16777619u;
        }
        return (int)hash;
    }

    public void Draw(IRenderer r, float camX, Vector2 screen)
    {
        // the sky: bands blending from the top colour to the bottom one
        const int Bands = 16;
        for (var i = 0; i < Bands; i++)
        {
            r.FillRect(new RectF(0, i * screen.Y / Bands, screen.X, screen.Y / Bands + 1), Mix(Theme.SkyTop, Theme.SkyBottom, i / (Bands - 1f)));
        }
        if (Theme.Stars)
        {
            foreach (var (at, size) in stars)
            {
                var x = Wrap(at.X - camX * 0.05f, 3000);
                if (x < screen.X)
                {
                    r.FillRect(new RectF(x, at.Y, size, size), new Color(255, 255, 230, (byte)(120 + size * 40)));
                }
            }
        }
        if (Theme.Clouds)
        {
            foreach (var (at, width) in clouds)
            {
                var x = Wrap(at.X - camX * 0.1f, 4000) - width;
                var white = new Color(255, 255, 255, 110);
                r.FillRect(new RectF(x, at.Y, width, 18), white);
                r.FillRect(new RectF(x + width * 0.2f, at.Y - 12, width * 0.45f, 14), white);
            }
        }
        var colors = new[] { Theme.Far, Theme.Mid, Theme.Near };
        for (var layer = 0; layer < Ridges.Length; layer++)
        {
            var (parallax, baseHeight, height, scale, shade) = Ridges[layer];
            var shift = camX * parallax;
            var offset = shift % Strip; // keep strips locked to the world so they don't shimmer
            for (var sx = -offset; sx < screen.X; sx += Strip)
            {
                var wx = sx + shift;
                var h = baseHeight + height * noise[layer].Fractal(wx * scale, layer * 7.3f, 4);
                r.FillRect(new RectF(sx, screen.Y - h, Strip, h), colors[(int)shade]);
                if (Theme.Ceiling)
                {
                    // caves: rock hangs from the roof too
                    var top = 40 + height * 0.6f * (noise[3].Fractal(wx * scale * 1.5f, layer * 3.1f, 3) + 0.4f);
                    r.FillRect(new RectF(sx, 0, Strip, MathF.Max(0, top - layer * 30)), colors[(int)shade]);
                }
            }
        }
    }

    static float Wrap(float x, float span) => ((x % span) + span) % span;

    static Color Mix(Color a, Color b, float t) => new(
        (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t),
        (byte)(a.B + (b.B - a.B) * t));
}
