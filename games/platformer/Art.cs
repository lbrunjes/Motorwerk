using System.Numerics;
using Motorwerk;

namespace Platformer;

/// <summary>How tiles should look this frame: the switch, editor markers, animation time, touched checkpoints.</summary>
public sealed record TileLook(bool SwitchOn, bool Editor, float Time, IReadOnlyDictionary<(int X, int Y), Color>? Checkpoints = null);

/// <summary>Drawing the level: tiles, elevators, crates and the sky, all in world units (a tile is 32).</summary>
public static class Art
{
    const int S = Level.TileSize;
    public const int CrateSize = 30;
    public const int ElevatorHeight = 12;

    /// <summary>Colours players can cycle through; the first eight are each slot's starting colour.</summary>
    public static readonly Color[] ColorChoices =
    [
        Color.Hex("#e74c3c"), Color.Hex("#3498db"), Color.Hex("#2ecc71"), Color.Hex("#f1c40f"),
        Color.Hex("#9b59b6"), Color.Hex("#e67e22"), Color.Hex("#1abc9c"), Color.Hex("#ff6fb5"),
        Color.Hex("#ffffff"), Color.Hex("#7f8c8d"), Color.Hex("#8e5a2b"), Color.Hex("#0b3d91"),
        Color.Hex("#b4ff39"), Color.Hex("#ff2d95"), Color.Hex("#00e5ff"), Color.Hex("#6c3483"),
        Color.Hex("#ff00ff"),
    ];

    public static Color SlotColor(int slot) => ColorChoices[slot % Level.MaxPlayers];

    static readonly Color SkyTop = Color.Hex("#1d2b53");
    static readonly Color SkyBottom = Color.Hex("#3b5b8c");

    /// <summary>The sky colour halfway down: what finished (faded) players fade towards.</summary>
    public static readonly Color SkyMid = Pen.Mix(SkyTop, SkyBottom, 0.5f);

    /// <summary>The night-sky gradient over a screen rectangle.</summary>
    public static void Sky(IRenderer r, RectF area)
    {
        const int bands = 32;
        for (var i = 0; i < bands; i++)
        {
            var y = area.Y + area.H * i / bands;
            r.FillRect(new RectF(area.X, y, area.W, area.H / bands + 1), Pen.Mix(SkyTop, SkyBottom, (i + 0.5f) / bands));
        }
    }

    /// <summary>Draws the tiles of a level that fall inside a world rectangle.</summary>
    public static void Tiles(Pen p, Level level, RectF visible, TileLook look)
    {
        var x0 = Math.Max(0, (int)MathF.Floor(visible.X / S));
        var y0 = Math.Max(0, (int)MathF.Floor(visible.Y / S));
        var x1 = Math.Min(level.Width - 1, (int)MathF.Floor((visible.X + visible.W) / S));
        var y1 = Math.Min(level.Height - 1, (int)MathF.Floor((visible.Y + visible.H) / S));
        for (var y = y0; y <= y1; y++)
        {
            for (var x = x0; x <= x1; x++)
            {
                if (level[x, y] != Tile.Empty)
                {
                    Draw(p, level[x, y], x, y, level[x, y - 1], look);
                }
            }
        }
    }

    static float Hash(int x, int y)
    {
        unchecked
        {
            var h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return (h ^ (h >> 16)) / 4294967296f;
        }
    }

    /// <summary>One tile at tile position (tx, ty). Above is the tile over it (ground gets grass unless covered).</summary>
    public static void Draw(Pen p, Tile id, int tx, int ty, Tile above, TileLook look)
    {
        float px = tx * S, py = ty * S;
        switch (id)
        {
            case Tile.Solid:
                {
                    p.Fill(px, py, S, S, Color.Hex("#6b4a2b"));
                    var h = Hash(tx, ty);
                    var speck = Color.Hex("#5a3d22");
                    p.Fill(px + 4 + h * 18, py + 10 + h * 12, 4, 3, speck);
                    p.Fill(px + 20 - h * 10, py + 22 - h * 8, 3, 3, speck);
                    if (above != Tile.Solid)
                    {
                        p.Fill(px, py, S, 6, Color.Hex("#4caf50"));
                        p.Fill(px, py + 6, S, 2, Color.Hex("#3d8b40"));
                    }
                    break;
                }
            case Tile.Platform:
                {
                    var dark = Color.Hex("#7d532a");
                    p.Fill(px, py, S, 8, Color.Hex("#b07a42"));
                    p.Fill(px, py + 8, S, 2, dark);
                    p.Fill(px + 4, py + 10, 3, 6, dark);
                    p.Fill(px + S - 7, py + 10, 3, 6, dark);
                    break;
                }
            case Tile.Spike:
                for (var i = 0; i < 2; i++)
                {
                    var x0 = px + i * S / 2f;
                    p.Tri(new(x0, py + S), new(x0 + S / 4f, py + S * 0.4f - 1), new(x0 + S / 2f, py + S), Color.Hex("#7f8a93"));
                    p.Tri(new(x0 + 1.5f, py + S), new(x0 + S / 4f, py + S * 0.4f + 1.5f), new(x0 + S / 2f - 1.5f, py + S), Color.Hex("#bfc6cc"));
                }
                break;
            case Tile.Lever:
                {
                    var cx = px + S / 2f;
                    var by = py + S - 6;
                    p.Fill(px + 6, by, S - 12, 6, Color.Hex("#555555"));
                    var angle = (look.SwitchOn ? 1 : -1) * 0.6f;
                    var knob = new Vector2(cx + MathF.Sin(angle) * 18, by - MathF.Cos(angle) * 18);
                    p.Line(new(cx, by), knob, 3, Color.Hex("#dddddd"));
                    p.Disc(knob, 4.5f, Color.Hex(look.SwitchOn ? "#e74c3c" : "#3498db"));
                    break;
                }
            case Tile.BlockA or Tile.BlockB:
                {
                    var red = id == Tile.BlockA;
                    if (red == look.SwitchOn)
                    {
                        p.Fill(px, py, S, S, Color.Hex(red ? "#c0392b" : "#2471a3"));
                        var edge = new Color(255, 255, 255, 90);
                        p.Fill(px + 3, py + 3, S - 6, 2, edge);
                        p.Fill(px + 3, py + S - 5, S - 6, 2, edge);
                        p.Fill(px + 3, py + 5, 2, S - 10, edge);
                        p.Fill(px + S - 5, py + 5, 2, S - 10, edge);
                    }
                    else
                    {
                        p.Dashed(px + 2, py + 2, S - 4, S - 4, 2, 4, 4, red ? new Color(231, 76, 60, 140) : new Color(52, 152, 219, 140));
                    }
                    break;
                }
            case Tile.Goal:
                Goal(p, px, py, look.Time);
                break;
            case Tile.Checkpoint:
                {
                    Color? owner = look.Checkpoints is { } owners && owners.TryGetValue((tx, ty), out var c) ? c : null;
                    p.Fill(px + 8, py + S - 4, 16, 4, Color.Hex("#555555"));
                    p.Fill(px + 14.5f, py + 6, 3, S - 9, Color.Hex(owner is null ? "#9a9a9a" : "#d8d8d8"));
                    var wave = owner is null ? 0 : MathF.Sin(look.Time * 7) * 2;
                    p.Tri(new(px + 17.5f, py + 6), new(px + 29, py + 11 + wave), new(px + 17.5f, py + 16), owner ?? Color.Hex("#6d6d6d"));
                    if (owner is { } glow)
                    {
                        p.Fill(px + 8, py + S - 6, 16, 2, Pen.Alpha(glow, 0.5f));
                    }
                    break;
                }
            case Tile.StairsR or Tile.StairsL:
                {
                    // Four steps; physically a smooth 45 degree ramp through the middle of each tread.
                    var right = id == Tile.StairsR;
                    for (var i = 0; i < 4; i++)
                    {
                        var h = 8 * i + 4 + (i == 3 ? 4 : 0);
                        var x = right ? px + i * 8 : px + S - (i + 1) * 8;
                        p.Fill(x, py + S - h, 8, h, Color.Hex("#8b8f96"));
                        p.Fill(x, py + S - h, 8, 2, Color.Hex("#b9bec6"));
                        p.Fill(right ? x : x + 7, py + S - h, 1, h, Color.Hex("#6f737a"));
                    }
                    break;
                }
            // Elevators, movers and crates move in the game, so are drawn there; the editor shows where they start.
            case Tile.Elevator when look.Editor:
                {
                    Elevator(p, px, py, S);
                    var arrow = new Color(255, 255, 255, 153);
                    p.Tri(new(px + S / 2f, py + 15), new(px + S / 2f + 6, py + 23), new(px + S / 2f - 6, py + 23), arrow);
                    p.Fill(px + S / 2f - 2, py + 23, 4, 6, arrow);
                    break;
                }
            case Tile.Mover when look.Editor:
                {
                    Elevator(p, px, py, S);
                    var arrow = new Color(255, 255, 255, 153);
                    p.Tri(new(px + 25, py + 21), new(px + 17, py + 15), new(px + 17, py + 27), arrow);
                    p.Fill(px + 7, py + 19, 10, 4, arrow);
                    break;
                }
            case Tile.Ladder:
                {
                    var rail = Color.Hex("#9c6b3a");
                    p.Fill(px + 6, py, 4, S, rail);
                    p.Fill(px + S - 10, py, 4, S, rail);
                    for (var i = 0; i < 3; i++)
                    {
                        p.Fill(px + 9, py + 5 + i * 11, S - 18, 3, Color.Hex("#c08a52"));
                    }
                    var shadow = new Color(0, 0, 0, 51);
                    p.Fill(px + 6, py, 1, S, shadow);
                    p.Fill(px + S - 10, py, 1, S, shadow);
                    break;
                }
            case Tile.Stop:
                {
                    // Faint in the game (players walk through it), clearer in the editor.
                    var yellow = Pen.Alpha(Color.Hex("#f1c40f"), look.Editor ? 0.9f : 0.35f);
                    p.Dashed(px + 2, py + 2, S - 4, S - 4, 2, 5, 4, yellow);
                    if (look.Editor)
                    {
                        p.Fill(px + 8, py + S / 2f - 2, S - 16, 4, yellow);
                    }
                    break;
                }
            case Tile.Crate when look.Editor:
                Crate(p, px + (S - CrateSize) / 2f, py + S - CrateSize, CrateSize, CrateSize);
                break;
            case Tile.Spawn when look.Editor:
                {
                    var center = new Vector2(px + S / 2f, py + S / 2f);
                    p.Disc(center, S / 2f - 4, new Color(255, 255, 255, 38));
                    p.Ring(center, S / 2f - 4, 2, Color.White);
                    p.Text("S", center, 14, Color.White, shadow: false);
                    break;
                }
        }
    }

    /// <summary>The goal: a pole with a waving checkered flag.</summary>
    static void Goal(Pen p, float px, float py, float t)
    {
        p.Fill(px + 5, py + S - 4, 12, 4, Color.Hex("#555555"));
        p.Fill(px + 9, py + 2, 3, S - 4, Color.Hex("#d8d8d8"));
        p.Disc(new(px + 10.5f, py + 2.5f), 2.5f, Color.Hex("#f1c40f"));
        const float fx = 12, fy = 4, fw = 17, fh = 12;
        const int cols = 4, rows = 3;
        for (var c = 0; c < cols; c++)
        {
            var wave = MathF.Sin(t * 6 + c * 0.9f) * 1.5f * c / cols;
            var wave2 = MathF.Sin(t * 6 + (c + 1) * 0.9f) * 1.5f * (c + 1) / cols;
            for (var r = 0; r < rows; r++)
            {
                float x0 = px + fx + c * fw / cols, x1 = px + fx + (c + 1) * fw / cols;
                float y0 = py + fy + r * fh / rows, y1 = py + fy + (r + 1) * fh / rows;
                p.Quad(new(x0, y0 + wave), new(x1, y0 + wave2), new(x1, y1 + wave2), new(x0, y1 + wave), (c + r) % 2 == 1 ? Color.Hex("#222222") : Color.White);
            }
        }
    }

    /// <summary>A moving platform's deck: grey with hazard stripes underneath.</summary>
    public static void Elevator(Pen p, float x, float y, float w)
    {
        p.Fill(x, y, w, ElevatorHeight, Color.Hex("#7f8c99"));
        p.Fill(x, y, w, 3, Color.Hex("#d5dde5"));
        for (var sx = 0; sx < w; sx += 8)
        {
            p.Fill(x + sx, y + ElevatorHeight - 3, MathF.Min(8, w - sx), 3, sx / 8 % 2 == 1 ? Color.Hex("#222222") : Color.Hex("#f1c40f"));
        }
        var side = Color.Hex("#5d6873");
        p.Fill(x, y + 3, 2, ElevatorHeight - 6, side);
        p.Fill(x + w - 2, y + 3, 2, ElevatorHeight - 6, side);
    }

    public static void Crate(Pen p, float x, float y, float w, float h)
    {
        var edge = Color.Hex("#7a4b1c");
        p.Fill(x, y, w, h, Color.Hex("#c8893f"));
        p.Fill(x, y, w, 3, edge);
        p.Fill(x, y + h - 3, w, 3, edge);
        p.Fill(x, y, 3, h, edge);
        p.Fill(x + w - 3, y, 3, h, edge);
        p.Line(new(x + 4, y + h - 4), new(x + w - 4, y + 4), 3, edge, round: false);
        p.Fill(x + 3, y + 3, w - 6, 2, new Color(255, 255, 255, 46));
    }
}
