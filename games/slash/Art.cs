using System.Numerics;
using Motorwerk;

namespace Slash;

/// <summary>
/// Everything is drawn from rectangles, so the game needs no image files. Positions here are screen pixels
/// (world position minus the camera).
/// </summary>
static class Art
{
    public static readonly Color Plate = Color.Hex("#4a525c"), PlateDark = Color.Hex("#363c44"), PlateTop = Color.Hex("#7d8792"),
        PlateShine = Color.Hex("#aab4bf"), Rivet = Color.Hex("#8c96a1"), Hazard = Color.Hex("#f2b705"),
        Rung = Color.Hex("#e0a81c"), StartColor = Color.Hex("#5ae6ff"), Steel = Color.Hex("#9aa4b0"), DoorColor = Color.Hex("#7a3e9d"), ExitColor = Color.Hex("#2ee6a6");
    const float C = Level.Cell;

    /// <summary>One tile of the level, or a power-up. Monsters are sprites: see <see cref="Sprite"/>.</summary>
    public static void Tile(IRenderer r, char tile, Vector2 at, float time)
    {
        switch (tile)
        {
            case Tiles.Floor:
                // a riveted steel deck panel with a tread-plate top
                r.FillRect(new RectF(at, new(C, C)), PlateDark);
                r.FillRect(new RectF(at + new Vector2(2, 8), new(C - 4, C - 11)), Plate);
                r.FillRect(new RectF(at, new(C, 6)), PlateTop);
                r.FillRect(new RectF(at, new(C, 2)), PlateShine);
                for (var x = 3; x < C; x += 8)
                {
                    r.FillRect(new RectF(at + new Vector2(x, 3), new(4, 2)), PlateDark);
                }
                foreach (var (x, y) in new[] { (5, 11), (32, 11), (5, 32), (32, 32) })
                {
                    r.FillRect(new RectF(at + new Vector2(x, y), new(3, 3)), Rivet);
                }
                r.FillRect(new RectF(at + new Vector2(0, C - 2), new(C, 2)), Color.Hex("#262a30"));
                break;
            case Tiles.OneWay:
                // a grated catwalk with a hazard-striped edge
                for (var x = 0; x < C; x += 8)
                {
                    r.FillRect(new RectF(at + new Vector2(x, 0), new(4, 3)), Hazard);
                    r.FillRect(new RectF(at + new Vector2(x + 4, 0), new(4, 3)), Color.Hex("#1e1e1e"));
                }
                r.FillRect(new RectF(at + new Vector2(0, 3), new(C, 7)), Steel);
                for (var x = 2; x < C; x += 6)
                {
                    r.FillRect(new RectF(at + new Vector2(x, 5), new(3, 3)), PlateDark);
                }
                r.FillRect(new RectF(at + new Vector2(0, 10), new(C, 2)), PlateDark);
                break;
            case Tiles.Ladder:
                r.FillRect(new RectF(at + new Vector2(6, 0), new(4, C)), Rung);
                r.FillRect(new RectF(at + new Vector2(30, 0), new(4, C)), Rung);
                for (var y = 4; y < C; y += 12)
                {
                    r.FillRect(new RectF(at + new Vector2(6, y), new(28, 4)), Steel);
                }
                break;
            case Tiles.RampUp or Tiles.RampDown:
                // a staircase of thin steel columns makes the slope
                for (var i = 0; i < 10; i++)
                {
                    var h = (tile == Tiles.RampUp ? i + 1 : 10 - i) * 4f;
                    r.FillRect(new RectF(at + new Vector2(i * 4, C - h), new(4, h)), Plate);
                    r.FillRect(new RectF(at + new Vector2(i * 4, C - h), new(4, 4)), PlateTop);
                    r.FillRect(new RectF(at + new Vector2(i * 4, C - h), new(4, 1)), PlateShine);
                }
                break;
            case Tiles.Crate:
                // a wooden shipping crate: dark frame, planks, a stepped diagonal brace and steel corners
                r.FillRect(new RectF(at, new(C, C)), Color.Hex("#6e4520"));
                r.FillRect(new RectF(at + new Vector2(4, 4), new(C - 8, C - 8)), Color.Hex("#b07a3c"));
                for (var y = 13; y < C - 4; y += 9)
                {
                    r.FillRect(new RectF(at + new Vector2(4, y), new(C - 8, 1)), Color.Hex("#8a5a2b"));
                }
                for (var i = 0; i < 8; i++)
                {
                    r.FillRect(new RectF(at + new Vector2(4 + i * 4, C - 10 - i * 4), new(6, 6)), Color.Hex("#8a5a2b"));
                }
                foreach (var corner in new Vector2[] { new(0, 0), new(C - 6, 0), new(0, C - 6), new(C - 6, C - 6) })
                {
                    r.FillRect(new RectF(at + corner, new(6, 6)), Steel);
                }
                break;
            case Tiles.Barrel:
                // a red fuel drum with steel rims and a hazard label
                r.FillRect(new RectF(at + new Vector2(5, 2), new(30, C - 2)), Color.Hex("#c0392b"));
                r.FillRect(new RectF(at + new Vector2(9, 2), new(4, C - 2)), Color.Hex("#e0705f"));
                r.FillRect(new RectF(at + new Vector2(29, 2), new(4, C - 2)), Color.Hex("#8e2a20"));
                foreach (var y in new[] { 2, 13, 26, C - 3 })
                {
                    r.FillRect(new RectF(at + new Vector2(4, y), new(32, 3)), Color.Hex("#5c6670"));
                }
                r.FillRect(new RectF(at + new Vector2(14, 16), new(12, 9)), Hazard);
                r.FillRect(new RectF(at + new Vector2(19, 17), new(2, 4)), Color.Black);
                r.FillRect(new RectF(at + new Vector2(19, 22), new(2, 2)), Color.Black);
                break;
            case Tiles.Door:
                r.FillRect(new RectF(at + new Vector2(4, -C + 4), new(32, C * 2 - 4)), Color.Hex("#3b1d4d"));
                r.FillRect(new RectF(at + new Vector2(8, -C + 8), new(24, C * 2 - 8)), DoorColor);
                r.FillRect(new RectF(at + new Vector2(25, 10), new(4, 4)), Color.Gold);
                break;
            case Tiles.Start:
                Teleporter(r, at, time, StartColor, C * 2 - 14);
                break;
            case Tiles.Spikes:
                for (var s = 0; s < 4; s++)
                {
                    for (var k = 0; k < 5; k++)
                    {
                        var w = 10 - k * 2f;
                        r.FillRect(new RectF(at + new Vector2(s * 10 + (10 - w) / 2, C - (k + 1) * 4), new(w, 4)), Steel);
                    }
                }
                break;
            case Tiles.Exit:
                Teleporter(r, at, time, ExitColor, C * 2 - 14);
                r.FillRect(new RectF(at + new Vector2(4, -C - 4), new(32, 14)), PlateDark);
                r.DrawText("EXIT", at + new Vector2(7, -C - 4), ExitColor, 11);
                break;
            default:
                if (Tiles.IsPowerUp(tile))
                {
                    PowerUp(r, tile, at, time);
                }
                break;
        }
    }

    /// <summary>
    /// A teleporter pad standing in the bottom of a tile: a steel base with a glowing emitter, and a see-through
    /// beam <paramref name="beam"/> pixels tall with rings of light rising up it. The start is cyan, the exit green.
    /// </summary>
    public static void Teleporter(IRenderer r, Vector2 at, float time, Color glow, float beam)
    {
        var pulse = 0.5f + 0.5f * MathF.Sin(time * 5);
        var emitter = C - 12;
        r.FillRect(new RectF(at + new Vector2(6, emitter - beam), new(28, beam)), glow with { A = (byte)(30 + 30 * pulse) });
        r.FillRect(new RectF(at + new Vector2(14, emitter - beam), new(12, beam)), glow with { A = (byte)(25 + 25 * pulse) });
        for (var k = 0; k < 3; k++)
        {
            var rise = (time * 0.9f + k / 3f) % 1;
            r.FillRect(new RectF(at + new Vector2(6, emitter - rise * beam), new(28, 2)), glow with { A = (byte)(220 * (1 - rise)) });
        }
        r.FillRect(new RectF(at + new Vector2(0, C - 6), new(C, 6)), PlateDark);
        r.FillRect(new RectF(at + new Vector2(3, C - 10), new(C - 6, 4)), PlateTop);
        r.FillRect(new RectF(at + new Vector2(3, C - 10), new(C - 6, 1)), PlateShine);
        r.FillRect(new RectF(at + new Vector2(7, emitter), new(26, 2)), glow);
        r.FillRect(new RectF(at + new Vector2(12, emitter), new(16, 2)), Color.White with { A = (byte)(120 + 135 * pulse) });
        r.FillRect(new RectF(at + new Vector2(2, C - 5), new(3, 3)), glow);
        r.FillRect(new RectF(at + new Vector2(C - 5, C - 5), new(3, 3)), glow);
    }

    /// <summary>A power-up bobbing in a tile-sized square.</summary>
    public static void PowerUp(IRenderer r, char kind, Vector2 at, float time)
    {
        var (color, letter) = PowerUpLook(kind);
        var y = 8 + MathF.Sin(time * 3) * 3;
        r.FillRect(new RectF(at + new Vector2(7, y), new(26, 26)), color);
        r.StrokeRect(new RectF(at + new Vector2(7, y), new(26, 26)), Color.White);
        r.DrawText(letter, at + new Vector2(14, y + 4), Color.Black, 16);
    }

    /// <summary>On screen, sprite frames are drawn at twice their size (24 pixel frames become 48).</summary>
    public const float SpriteScale = 2;

    /// <summary>
    /// The monster sprite sheets (made by tools/make-sprites.py), by tile code. Each has idle or walk, then hurt
    /// and die; the turret and drone also have shoot, the walker fall, and the patroller hops and turns.
    /// </summary>
    public static Dictionary<char, SpriteSheet> LoadMonsters(Engine engine) => new()
    {
        [Tiles.Turret] = engine.Assets.Sheet("monsters/turret.png", "monsters/turret.json"),
        [Tiles.Walker] = engine.Assets.Sheet("monsters/walker.png", "monsters/walker.json"),
        [Tiles.Patroller] = engine.Assets.Sheet("monsters/patroller.png", "monsters/patroller.json"),
        [Tiles.Flyer] = engine.Assets.Sheet("monsters/drone.png", "monsters/drone.json"),
    };

    /// <summary>
    /// The players' sprite sheets, one per player colour (made by tools/make-sprites.py): idle, run, jump, fall,
    /// duck, climb, slash, hurt and die, plus "gun", the arm and blaster the game turns to where the player aims.
    /// </summary>
    public static SpriteSheet[] LoadHeroes(Engine engine) =>
        [.. Enumerable.Range(1, InputState.MaxPads).Select(i => engine.Assets.Sheet($"hero/p{i}.png", "hero/hero.json"))];

    /// <summary>The animation a monster plays when nothing is happening to it.</summary>
    public static string RestingAnimation(char kind) => kind switch
    {
        Tiles.Turret => "idle",
        Tiles.Flyer => "fly",
        Tiles.Patroller => "hop",
        _ => "walk",
    };

    /// <summary>
    /// One sprite frame, scaled up and standing on the bottom middle of <paramref name="feet"/> (a hit box, or a
    /// tile), so the art lines up with what can be hit whatever size the frame is.
    /// </summary>
    public static void Sprite(IRenderer r, SpriteSheet sheet, int frame, RectF feet, bool flipX)
    {
        if (sheet.Frames.Count == 0)
        {
            return;
        }
        var source = sheet.Frames[(frame % sheet.Frames.Count + sheet.Frames.Count) % sheet.Frames.Count];
        var size = source.Size * SpriteScale;
        r.DrawTexture(sheet.Texture, source, new RectF(feet.Center.X - size.X / 2, feet.Y + feet.H - size.Y, size.X, size.Y), 0, flipX);
    }

    /// <summary>A monster's first resting frame, for the editor: standing in a level tile, or squeezed into a box.</summary>
    public static void MonsterIcon(IRenderer r, SpriteSheet sheet, char kind, RectF where, bool fit = false)
    {
        var frame = sheet.Animations.TryGetValue(RestingAnimation(kind), out var clip) && clip.Frames.Length > 0 ? clip.Frames[0] : 0;
        if (!fit)
        {
            Sprite(r, sheet, frame, where, false);
            return;
        }
        var source = sheet.Frames.Count > 0 ? sheet.Frames[frame % sheet.Frames.Count] : new RectF(0, 0, 1, 1);
        r.DrawTexture(sheet.Texture, source, where, 0, false);
    }

    public static (Color Color, string Letter) PowerUpLook(char kind) => kind switch
    {
        Tiles.Heart => (Color.Hex("#ff4d6d"), "+"),
        Tiles.Rapid => (Color.Hex("#ffd84a"), "R"),
        Tiles.Spread => (Color.Hex("#4ea8ff"), "S"),
        _ => (Color.Hex("#6ee06e"), "J"),
    };
}
