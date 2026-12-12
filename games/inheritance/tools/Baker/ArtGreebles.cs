namespace Inheritance.Baker;

static partial class Art
{
    /// <summary>
    /// Greebles: small details laid over floors and walls to break up the tile grid. Floor greebles first (seen from
    /// above, so the game may turn them any way), then wall greebles (seen face on, below a wall's cap). They lean on
    /// greys and translucent shading so they take on the colours of whatever biome they're laid over.
    /// </summary>
    static void Greebles(string path)
    {
        const int cols = 8;
        var count = Sheets.FloorGreebles.Length + Sheets.WallGreebles.Length;
        var canvas = new Canvas(cols * C, (count + cols - 1) / cols * C);
        for (var i = 0; i < count; i++)
        {
            var cell = new Canvas(C, C);
            var light = new Canvas(C, C);
            var floor = i < Sheets.FloorGreebles.Length;
            var name = floor ? Sheets.FloorGreebles[i] : Sheets.WallGreebles[i - Sheets.FloorGreebles.Length];
            var rng = new Rng("greeble", floor ? "floor" : "wall", name);
            if (floor)
            {
                FloorGreeble(cell, name, rng);
            }
            else
            {
                WallGreeble(cell, light, name, rng);
            }
            var final = new Canvas(C, C);
            final.Blit(light, 0, 0);
            final.Blit(cell, 0, 0);
            canvas.Blit(final, i % cols * C, i / cols * C);
        }
        canvas.Save(path);
    }

    static readonly Rgba Shadow = Rgba.Hex("#000000").WithAlpha(70);
    static readonly Rgba Sheen = Rgba.Hex("#ffffff").WithAlpha(40);

    static void FloorGreeble(Canvas c, string name, Rng rng)
    {
        var metal = Rgba.Hex("#3e4452");
        switch (name)
        {
            case "manhole":
                // a lid in a lit rim, with a diagonal tread and two pry holes
                c.Ellipse(16.5f, 16.5f, 10, 10, Shadow);
                c.Ball(16, 16, 10, 10, metal, false);
                c.Ellipse(16, 16, 8.5f, 8.5f, metal.Shade(-0.25f));
                for (var y = 9; y < 24; y++)
                {
                    for (var x = 9; x < 24; x++)
                    {
                        var inside = MathF.Pow(x + 0.5f - 16, 2) + MathF.Pow(y + 0.5f - 16, 2) < 7.5f * 7.5f;
                        if (inside && (x + y) % 4 == 0)
                        {
                            c.Set(x, y, metal.Shade(0.1f));
                        }
                    }
                }
                c.Rect(11, 15, 2, 2, Rgba.Hex("#0d0f12"));
                c.Rect(20, 15, 2, 2, Rgba.Hex("#0d0f12"));
                break;
            case "drain":
                c.Rect(8, 12, 17, 10, Shadow);
                c.Bevel(7, 11, 17, 10, metal);
                c.Rect(9, 13, 13, 6, Rgba.Hex("#0d0f12"));
                for (var x = 9; x < 22; x += 3)
                {
                    c.Rect(x, 13, 1, 6, metal.Shade(0.2f));
                }
                break;
            case "patch":
                // a blob of newer surface: darker, with a lit rim where it sits proud
                {
                    var (rx, ry) = (rng.Range(8, 12), rng.Range(6, 9));
                    for (var y = 0; y < C; y++)
                    {
                        for (var x = 0; x < C; x++)
                        {
                            var d = MathF.Sqrt(MathF.Pow((x - 16) / (float)rx, 2) + MathF.Pow((y - 16) / (float)ry, 2)) + rng.Range(-0.08f, 0.08f);
                            if (d < 0.86f)
                            {
                                c.Set(x, y, Rgba.Hex("#000000").WithAlpha(50));
                            }
                            else if (d < 1)
                            {
                                c.Set(x, y, y < 16 ? Sheen : Rgba.Hex("#000000").WithAlpha(80));
                            }
                        }
                    }
                }
                break;
            case "slab":
                // a slab sunk a little: dark edges top and left, lit bottom and right
                c.Rect(8, 9, 16, 14, Rgba.Hex("#000000").WithAlpha(25));
                c.Rect(8, 9, 16, 1, Rgba.Hex("#000000").WithAlpha(90));
                c.Rect(8, 10, 1, 13, Rgba.Hex("#000000").WithAlpha(70));
                c.Rect(8, 22, 16, 1, Sheen);
                c.Rect(23, 10, 1, 12, Sheen);
                c.Line(12, 12, 17, 18, Rgba.Hex("#000000").WithAlpha(70));
                break;
            case "vent":
                c.Rect(9, 9, 16, 16, Shadow);
                c.Bevel(8, 8, 16, 16, Rgba.Hex("#5d6370"));
                c.Rect(10, 10, 12, 12, Rgba.Hex("#15171d"));
                for (var y = 11; y < 22; y += 2)
                {
                    c.Rect(10, y, 12, 1, Rgba.Hex("#7d8292"));
                }
                foreach (var (x, y) in new[] { (9, 9), (22, 9), (9, 22), (22, 22) })
                {
                    c.Set(x, y, Rgba.Hex("#c9d2e0"));
                }
                break;
            case "cables":
                foreach (var (offset, color) in new[] { (0, "#1b1b22"), (4, "#3a2a2a"), (7, "#22303a") })
                {
                    var col = Rgba.Hex(color);
                    var (px, py) = (3, 10 + offset + (int)(MathF.Sin((3 + offset * 3) / 5f) * 3));
                    for (var x = 4; x < C - 3; x++)
                    {
                        var y = 10 + offset + (int)(MathF.Sin((x + offset * 3) / 5f) * 3);
                        c.Line(px, py + 1, x, y + 1, Shadow);
                        c.Line(px, py, x, y, col);
                        c.Set(x, y, col.Shade(0.35f));
                        (px, py) = (x, y);
                    }
                }
                break;
            case "pebbles":
                for (var k = 0; k < 14; k++)
                {
                    var (x, y) = (rng.Range(6, 26), rng.Range(6, 26));
                    var stone = Rgba.Hex("#6e6a65").Shade(rng.Range(-0.25f, 0.2f));
                    c.Set(x + 1, y + 1, Shadow);
                    c.Set(x, y, stone);
                    c.Set(x + 1, y, stone.Shade(-0.2f));
                    c.Set(x, y - 1, stone.Shade(0.3f));
                }
                break;
            case "rocks":
                foreach (var (x, y, r) in new[] { (12f, 14f, 4f), (19f, 18f, 3f), (14f, 21f, 2.2f) })
                {
                    c.Ellipse(x + 1, y + 1.5f, r, r * 0.8f, Shadow);
                    c.Ball(x, y, r, r * 0.8f, Rgba.Hex("#6e6a65").Shade(rng.Range(-0.1f, 0.1f)));
                }
                break;
            case "weeds":
                // a tuft growing out of a crack
                c.Line(6, 18, 26, 15, Rgba.Hex("#000000").WithAlpha(90));
                for (var k = 0; k < 9; k++)
                {
                    var bx = rng.Range(10, 22);
                    var tip = (bx + rng.Range(-4, 5), 16 - rng.Range(3, 9));
                    var green = Rgba.Hex("#4a7a3a").Shade(rng.Range(-0.2f, 0.2f));
                    c.Line(bx, 17, tip.Item1, tip.Item2, green);
                    c.Set(tip.Item1, tip.Item2, green.Shade(0.3f));
                }
                break;
            case "moss":
                for (var y = 0; y < C; y++)
                {
                    for (var x = 0; x < C; x++)
                    {
                        var d = MathF.Sqrt(MathF.Pow(x - 15, 2) + MathF.Pow(y - 17, 2) * 1.5f) / 11;
                        if (d < 1 && Canvas.Dither(x, y, (1 - d) * 0.9f))
                        {
                            c.Set(x, y, Rgba.Hex("#4a6a3a").Shade(rng.Range(-0.15f, 0.15f)).WithAlpha(190));
                        }
                    }
                }
                break;
            case "bolts":
                c.Rect(5, 14, 23, 7, Shadow);
                c.Bevel(4, 13, 23, 6, metal.Shade(0.1f));
                for (var x = 7; x < 26; x += 6)
                {
                    c.Ball(x, 15.5f, 1.5f, 1.5f, Rgba.Hex("#9aa4b0"), false);
                }
                break;
            case "hazard":
                // worn floor paint: yellow and black stripes, half rubbed away
                for (var x = 2; x < 30; x++)
                {
                    for (var y = 13; y < 19; y++)
                    {
                        if (rng.Chance(0.8))
                        {
                            c.Set(x, y, Rgba.Hex((x + y) / 3 % 2 == 0 ? "#f2b705" : "#15171d").WithAlpha(150));
                        }
                    }
                }
                break;
            case "papers":
                c.Rect(9, 10, 12, 15, Shadow);
                c.Bevel(8, 9, 12, 15, Rgba.Hex("#a8a498"), 0.1f, -0.15f);
                for (var y = 12; y < 22; y += 2)
                {
                    c.Rect(10, y, rng.Range(4, 9), 1, Rgba.Hex("#8a8678"));
                }
                c.Rect(17, 17, 10, 8, Shadow);
                c.Bevel(16, 16, 10, 8, Rgba.Hex("#9a8088"), 0.1f, -0.15f);
                c.Rect(18, 18, 6, 3, Rgba.Hex("#7a3e5a"));
                break;
            case "scuffs":
                for (var k = 0; k < 4; k++)
                {
                    var (x, y) = (rng.Range(6, 20), rng.Range(8, 24));
                    var len = rng.Range(5, 11);
                    c.Line(x, y, x + len, y + rng.Range(-2, 3), Rgba.Hex("#000000").WithAlpha(55));
                }
                break;
            case "stain":
                // oil: a dark pool with a faint rainbow sheen
                c.Ellipse(16, 17, 10, 7, Rgba.Hex("#05060a").WithAlpha(90));
                c.Ellipse(16, 17, 7, 4.5f, Rgba.Hex("#05060a").WithAlpha(70));
                c.Line(11, 14, 15, 13, Rgba.Hex("#7a4ab0").WithAlpha(70));
                c.Line(15, 13, 20, 14, Rgba.Hex("#3ab0a0").WithAlpha(70));
                c.Line(12, 15, 18, 15, Rgba.Hex("#b0a03a").WithAlpha(50));
                break;
            default:
                // socket: a service plate let into the floor
                c.Rect(12, 12, 10, 10, Shadow);
                c.Bevel(11, 11, 10, 10, Rgba.Hex("#8a909e"));
                c.Inset(13, 13, 6, 6, Rgba.Hex("#3e4452"));
                c.Set(14, 15, Rgba.Hex("#0d0f12"));
                c.Set(17, 15, Rgba.Hex("#0d0f12"));
                c.Set(12, 12, Rgba.Hex("#c9d2e0"));
                c.Set(19, 19, Rgba.Hex("#c9d2e0"));
                break;
        }
    }

    /// <summary>A wall greeble: drawn on the wall's face (below its cap, which ends at y = 10).</summary>
    static void WallGreeble(Canvas c, Canvas light, string name, Rng rng)
    {
        var metal = Rgba.Hex("#5d6370");
        switch (name)
        {
            case "vent":
                c.Rect(11, 15, 13, 9, Shadow);
                c.Bevel(10, 14, 13, 9, metal);
                for (var y = 16; y < 22; y += 2)
                {
                    c.Rect(11, y, 11, 1, Rgba.Hex("#15171d"));
                }
                c.Rect(12, 23, 9, 3, Rgba.Hex("#000000").WithAlpha(40));
                break;
            case "ac":
                c.Rect(8, 14, 18, 13, Shadow);
                c.Bevel(7, 13, 18, 12, Rgba.Hex("#9aa4b0"));
                c.Ball(13, 19, 4, 4, Rgba.Hex("#3e4452"), false);
                c.Line(10, 19, 16, 19, Rgba.Hex("#7d8292"));
                c.Line(13, 16, 13, 22, Rgba.Hex("#7d8292"));
                for (var y = 15; y < 24; y += 2)
                {
                    c.Rect(19, y, 5, 1, Rgba.Hex("#6c757d"));
                }
                c.Rect(8, 25, 2, 2, Rgba.Hex("#3e4452"));
                c.Rect(22, 25, 2, 2, Rgba.Hex("#3e4452"));
                // a drip stain under it
                for (var y = 27; y < 32; y++)
                {
                    c.Set(12, y, Rgba.Hex("#000000").WithAlpha((byte)(80 - (y - 27) * 14)));
                }
                break;
            case "box":
                c.Rect(13, 10, 2, 8, metal.Shade(-0.2f));
                c.Rect(13, 10, 1, 8, metal.Shade(0.2f));
                c.Rect(11, 18, 10, 11, Shadow);
                c.Bevel(10, 17, 10, 11, Rgba.Hex("#6c757d"));
                c.Rect(12, 20, 6, 3, Rgba.Hex("#f2b705"));
                c.Set(14, 21, Rgba.Hex("#15171d"));
                c.Set(15, 21, Rgba.Hex("#15171d"));
                c.Rect(18, 24, 1, 2, Rgba.Hex("#c9d2e0"));
                break;
            case "pipe":
                c.Rect(9, 10, 6, 22, Shadow);
                foreach (var (x, band) in new[] { (8, 0.2f), (9, 0.4f), (10, 0f), (11, -0.2f), (12, -0.4f) })
                {
                    c.Rect(x, 10, 1, 22, metal.Shade(band));
                }
                c.Bevel(7, 16, 7, 3, Rgba.Hex("#3e4452"));
                c.Bevel(7, 26, 7, 3, Rgba.Hex("#3e4452"));
                c.Rect(10, 19, 2, 4, Rgba.Hex("#7a4a2a").WithAlpha(160));
                break;
            case "poster":
                {
                    var paper = Rgba.Hex(rng.Pick(["#c84a7a", "#3a86c8", "#e0a81c"])).Shade(-0.15f);
                    c.Rect(10, 13, 13, 16, Shadow);
                    c.Rect(9, 12, 13, 16, paper);
                    c.Rect(10, 13, 11, 7, paper.Shade(-0.35f));
                    c.Ball(15, 16, 2.5f, 2.5f, paper.Shade(0.4f), false);
                    c.Rect(10, 22, 11, 2, Rgba.Hex("#e8e6e3"));
                    c.Rect(10, 25, 7, 1, paper.Shade(0.35f));
                    c.Erase(20, 26, 2, 2);
                    c.Set(21, 25, Rgba.Clear);
                    c.Set(20, 26, paper.Shade(0.3f));
                    break;
                }
            case "flyers":
                foreach (var (x, y, color) in new[] { (8, 14, "#d8d4c8"), (15, 17, "#c8d8a8"), (11, 21, "#e8c8c0") })
                {
                    c.Rect(x + 1, y + 1, 8, 8, Shadow);
                    c.Rect(x, y, 8, 8, Rgba.Hex(color));
                    c.Rect(x + 1, y + 2, 6, 1, Rgba.Hex("#3a3a3a"));
                    c.Rect(x + 1, y + 4, 4, 1, Rgba.Hex("#7a7a7a"));
                }
                break;
            case "torn":
                // what's left of a poster: ragged strips and tape
                for (var x = 9; x < 23; x++)
                {
                    var top = 13 + rng.Range(0, 4);
                    var bottom = 27 - rng.Range(0, 9);
                    if (rng.Chance(0.75))
                    {
                        c.Rect(x, top, 1, Math.Max(1, bottom - top), Rgba.Hex("#c8b8a0").Shade(rng.Range(-0.15f, 0.05f)));
                    }
                }
                c.Rect(8, 12, 3, 2, Rgba.Hex("#e8e0b0").WithAlpha(200));
                c.Rect(21, 12, 3, 2, Rgba.Hex("#e8e0b0").WithAlpha(200));
                break;
            case "lamp":
                light.Glow(16, 22, 13, Rgba.Hex("#ffd9a0"), 70);
                c.Rect(15, 12, 2, 4, Rgba.Hex("#2a2d3a"));
                c.Bevel(11, 15, 10, 4, Rgba.Hex("#3e4452"));
                c.Rect(12, 19, 8, 2, Rgba.Hex("#fff2c8"));
                c.Rect(13, 21, 6, 1, Rgba.Hex("#ffd9a0").WithAlpha(150));
                break;
            case "stickers":
                for (var k = 0; k < 7; k++)
                {
                    var (x, y) = (rng.Range(7, 23), rng.Range(13, 27));
                    var (w, h) = (rng.Range(3, 6), rng.Range(2, 5));
                    c.Bevel(x, y, w, h, Rgba.Hex(rng.Pick(["#ff4fa3", "#36e0ff", "#ffd166", "#7dff9a", "#e8e6e3", "#ff3355"])).Shade(-0.15f), 0.2f, -0.2f);
                }
                break;
            case "plate":
                c.Rect(9, 15, 15, 13, Shadow);
                c.Bevel(8, 14, 15, 13, Rgba.Hex("#6c757d"));
                c.Rect(10, 19, 11, 1, Rgba.Hex("#7a4a2a").WithAlpha(120));
                foreach (var (x, y) in new[] { (10, 16), (20, 16), (10, 24), (20, 24) })
                {
                    c.Set(x, y, Rgba.Hex("#c9d2e0"));
                    c.Set(x + 1, y + 1, Rgba.Hex("#3e4452"));
                }
                break;
            case "cable":
                // a cable sagging along the wall between two clips
                for (var x = 0; x < C; x++)
                {
                    var y = 14 + (int)(MathF.Sin(x / (float)C * MathF.PI) * 7);
                    c.Set(x, y + 1, Shadow);
                    c.Set(x, y, Rgba.Hex("#15171d"));
                }
                c.Bevel(0, 13, 3, 3, Rgba.Hex("#9aa4b0"));
                c.Bevel(29, 13, 3, 3, Rgba.Hex("#9aa4b0"));
                break;
            case "camera":
                light.Glow(22, 17, 4, Rgba.Hex("#ff3355"), 80);
                c.Rect(8, 12, 2, 6, Rgba.Hex("#3e4452"));
                c.Rect(8, 15, 6, 2, Rgba.Hex("#3e4452"));
                c.Rect(13, 16, 11, 6, Shadow);
                c.Bevel(12, 14, 11, 6, Rgba.Hex("#c9d2e0"));
                c.Bevel(22, 15, 3, 4, Rgba.Hex("#2a2d3a"));
                c.Set(23, 16, Rgba.Hex("#5ae6ff"));
                c.Set(14, 15, Rgba.Hex("#ff3355"));
                break;
            case "fuse":
                c.Rect(10, 13, 13, 16, Shadow);
                c.Bevel(9, 12, 13, 16, Rgba.Hex("#8a909e"));
                c.Inset(11, 14, 9, 6, Rgba.Hex("#e8e6e3"));
                c.Line(15, 18, 17, 15, Rgba.Hex("#b3263c"));
                for (var x = 11; x < 20; x += 2)
                {
                    c.Rect(x, 22, 1, 4, Rgba.Hex("#2a2d3a"));
                }
                break;
            case "moss":
                for (var y = 14; y < C; y++)
                {
                    for (var x = 0; x < C; x++)
                    {
                        var reach = 31 - (int)(MathF.Sin(x / 3.5f) * 3 + MathF.Sin(x / 1.7f) * 2 + 9);
                        if (y >= reach && Canvas.Dither(x, y, Math.Min(1, (y - reach) / 5f + 0.3f)))
                        {
                            c.Set(x, y, Rgba.Hex("#3a5a2e").Shade(rng.Range(-0.1f, 0.2f)).WithAlpha(200));
                        }
                    }
                }
                break;
            case "drip":
                // rust and water run down from the cap
                for (var k = 0; k < 4; k++)
                {
                    var x = rng.Range(4, 28);
                    var len = rng.Range(6, 20);
                    var stain = Rgba.Hex(k % 2 == 0 ? "#7a4a2a" : "#000000");
                    for (var y = 0; y < len; y++)
                    {
                        c.Set(x, 11 + y, stain.WithAlpha((byte)(110 * (1 - y / (float)len))));
                        if (y < len / 3)
                        {
                            c.Set(x + 1, 11 + y, stain.WithAlpha(50));
                        }
                    }
                }
                break;
            default:
                // plaque: an enamel number plate
                c.Rect(12, 15, 9, 7, Shadow);
                c.Bevel(11, 14, 9, 7, Rgba.Hex("#2a4a8a"));
                c.Frame(12, 15, 7, 5, Rgba.Hex("#e8e6e3"));
                c.Rect(14, 16, 1, 3, Rgba.Hex("#e8e6e3"));
                c.Rect(16, 16, 2, 1, Rgba.Hex("#e8e6e3"));
                c.Rect(17, 17, 1, 2, Rgba.Hex("#e8e6e3"));
                break;
        }
    }
}
