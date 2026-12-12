namespace Inheritance.Baker;

static partial class Art
{
    /// <summary>Per-biome colours: floor, alternate floor, wall face, wall cap, accent (neon/trim).</summary>
    sealed record Palette(string Floor, string Alt, string Wall, string Cap, string Accent, string Pattern);

    static readonly Dictionary<string, Palette> Palettes = new()
    {
        ["street"] = new("#3a3d46", "#24262d", "#4a3f55", "#6b5c7a", "#ff4fa3", "pavement"),
        ["alley"] = new("#33302e", "#2a2725", "#5a3b32", "#7a5244", "#ffb020", "brick"),
        ["sewer"] = new("#2f3a33", "#3d4a3f", "#3a4a3e", "#55685a", "#7dff9a", "brick"),
        ["roof"] = new("#4a4a52", "#5b5240", "#3a3a44", "#5a5a66", "#36e0ff", "gravel"),
        ["shop"] = new("#6b5a48", "#7a3e3e", "#5a4a6b", "#7d6a92", "#ffd166", "boards"),
        ["corp"] = new("#c9ccd6", "#2b2d42", "#3a4a6b", "#6a86b8", "#5ae6ff", "tiles"),
        ["bar"] = new("#4a3328", "#7a2d3e", "#2e2438", "#4a3a5e", "#ff4fa3", "boards"),
        ["apartment"] = new("#5c5245", "#6b4a5a", "#6b6455", "#8a826f", "#ffb020", "boards"),
        ["ruin"] = new("#3b3936", "#1f1d1c", "#4d4a47", "#6e6a65", "#ff6a1f", "rubble"),
        ["clinic"] = new("#d6dde0", "#9ec9c2", "#7a9aa8", "#a6c4d0", "#40e0a0", "tiles"),
    };

    static void Tiles(string path)
    {
        var canvas = new Canvas(Sheets.TileColumns * C, Sheets.Biomes.Length * C);
        for (var b = 0; b < Sheets.Biomes.Length; b++)
        {
            var pal = Palettes[Sheets.Biomes[b]];
            var oy = b * C;
            for (var v = 0; v < Sheets.FloorVariants; v++)
            {
                Floor(canvas, v * C, oy, Rgba.Hex(pal.Floor), pal.Pattern, new Rng(b, "floor", v));
            }
            Floor(canvas, Sheets.AltFloor * C, oy, Rgba.Hex(pal.Alt), Sheets.Biomes[b] == "street" ? "road" : pal.Pattern, new Rng(b, "alt"));
            for (var v = 0; v < Sheets.WallVariants; v++)
            {
                Wall(canvas, (4 + v) * C, oy, pal, new Rng(b, "wall", v), v);
            }
            Wall(canvas, Sheets.WindowWall * C, oy, pal, new Rng(b, "window"), 0);
            var wx = Sheets.WindowWall * C;
            var lit = Rgba.Hex(pal.Accent);
            canvas.Glow(wx + 16, oy + 18, 13, lit, 40);
            canvas.Bevel(wx + 6, oy + 12, 20, 14, Rgba.Hex(pal.Wall).Shade(-0.35f), -0.2f, 0.2f);
            canvas.Gradient(wx + 8, oy + 14, 16, 10, lit.Shade(0.3f), lit.Shade(-0.25f), 3);
            canvas.Line(wx + 10, oy + 22, wx + 14, oy + 15, lit.Shade(0.6f));
            canvas.Line(wx + 18, oy + 23, wx + 22, oy + 16, lit.Shade(0.45f));
            canvas.Rect(wx + 15, oy + 14, 2, 10, Rgba.Hex(pal.Wall).Shade(-0.4f));
            canvas.Rect(wx + 5, oy + 26, 22, 2, Rgba.Hex(pal.Cap).Shade(0.1f));
            canvas.Rect(wx + 5, oy + 28, 22, 1, Rgba.Outline.WithAlpha(120));
            Water(canvas, Sheets.Water * C, oy, Sheets.Biomes[b]);
            ExitTiles(canvas, oy, pal, b);
        }
        canvas.Save(path);
    }

    static void Floor(Canvas c, int ox, int oy, Rgba color, string pattern, Rng rng)
    {
        c.Rect(ox, oy, C, C, color);
        // pixels wrap inside the cell, so the tile repeats seamlessly
        void At(int x, int y, Rgba col) => c.Set(ox + ((x % C) + C) % C, oy + ((y % C) + C) % C, col);
        // faint large-scale wear: a few dithered blotches, lighter and darker
        for (var i = 0; i < 3; i++)
        {
            var (bx, by, r) = (rng.Range(0, C), rng.Range(0, C), rng.Range(5, 10));
            var tone = color.Shade(i == 0 ? 0.05f : -0.07f);
            for (var y = -r; y <= r; y++)
            {
                for (var x = -r; x <= r; x++)
                {
                    var d = MathF.Sqrt(x * x + y * y) / r;
                    if (d < 1 && Canvas.Dither(bx + x, by + y, (1 - d) * 0.7f))
                    {
                        At(bx + x, by + y, tone);
                    }
                }
            }
        }
        c.Noise(ox, oy, C, C, color, 0.06f, 0.12f, rng);
        switch (pattern)
        {
            case "pavement":
                // two slabs by two: a dark seam, a lit edge below and right of it, the odd crack
                for (var i = 0; i < C; i++)
                {
                    At(i, 15, color.Shade(-0.3f));
                    At(15, i, color.Shade(-0.3f));
                    At(i, 16, color.Shade(0.1f));
                    At(16, i, color.Shade(0.1f));
                }
                if (rng.Chance(0.6))
                {
                    var (x, y) = (rng.Range(2, 13), rng.Range(2, 13));
                    for (var k = 0; k < 7; k++)
                    {
                        At(x, y, color.Shade(-0.28f));
                        (x, y) = (x + rng.Range(0, 2), y + rng.Range(0, 2));
                    }
                }
                break;
            case "road":
                c.Noise(ox, oy, C, C, color, 0.12f, 0.35f, rng);
                for (var k = 0; k < 6; k++)
                {
                    At(rng.Range(0, C), rng.Range(0, C), color.Shade(0.25f));
                }
                break;
            case "boards":
                // planks of slightly different tones, with grain, seams and nail heads
                for (var y = 0; y < C; y += 8)
                {
                    var plank = color.Shade(rng.Range(-0.08f, 0.06f));
                    c.Rect(ox, oy + y, C, 8, plank);
                    c.Rect(ox, oy + y, C, 1, plank.Shade(0.12f));
                    c.Rect(ox, oy + y + 7, C, 1, plank.Shade(-0.35f));
                    for (var g = 0; g < 2; g++)
                    {
                        var gy = y + rng.Range(2, 6);
                        var gx = rng.Range(0, C);
                        c.Rect(ox + gx, oy + gy, Math.Min(rng.Range(5, 12), C - gx), 1, plank.Shade(-0.1f));
                    }
                    var joint = (y * 7 + 5) % C;
                    c.Rect(ox + joint, oy + y, 1, 7, plank.Shade(-0.35f));
                    c.Set(ox + (joint + 2) % C, oy + y + 2, plank.Shade(-0.4f));
                    c.Set(ox + (joint + 2) % C, oy + y + 5, plank.Shade(-0.4f));
                }
                break;
            case "tiles":
                // four tiles: grout, a lit top-left edge on each, and a soft reflection
                for (var ty = 0; ty < C; ty += 16)
                {
                    for (var tx = 0; tx < C; tx += 16)
                    {
                        c.Rect(ox + tx, oy + ty, 16, 1, color.Shade(-0.18f));
                        c.Rect(ox + tx, oy + ty, 1, 16, color.Shade(-0.18f));
                        c.Rect(ox + tx + 1, oy + ty + 1, 14, 1, color.Shade(0.12f));
                        c.Rect(ox + tx + 1, oy + ty + 2, 1, 13, color.Shade(0.06f));
                    }
                }
                for (var k = 0; k < 6; k++)
                {
                    At(20 + k, 4 + k, color.Shade(0.15f));
                    At(22 + k, 4 + k, color.Shade(0.08f));
                }
                break;
            case "gravel":
                for (var k = 0; k < 26; k++)
                {
                    var (x, y) = (rng.Range(0, C), rng.Range(0, C));
                    var stone = color.Shade(rng.Range(-0.2f, 0.2f));
                    At(x, y, stone);
                    At(x + 1, y, stone.Shade(-0.2f));
                    At(x, y - 1, stone.Shade(0.25f));
                }
                break;
            case "rubble":
                for (var i = 0; i < rng.Range(1, 4); i++)
                {
                    var (x, y, w, h) = (rng.Range(0, 27), rng.Range(0, 28), rng.Range(2, 6), rng.Range(2, 4));
                    var chunk = color.Shade(rng.Range(-0.05f, 0.12f));
                    c.Rect(ox + x + 1, oy + y + 1, w, h, color.Shade(-0.25f));
                    c.Bevel(ox + x, oy + y, w, h, chunk, 0.1f, -0.15f);
                }
                break;
            default:
                // cobbles: rounded stones in offset rows, lit on top, mortar between
                c.Rect(ox, oy, C, C, color.Shade(-0.3f));
                for (var y = 0; y < C; y += 8)
                {
                    var shift = (y / 8) % 2 * 5;
                    for (var x = -10; x < C; x += 10)
                    {
                        var stone = color.Shade(rng.Range(-0.08f, 0.08f));
                        for (var yy = 0; yy < 7; yy++)
                        {
                            for (var xx = 0; xx < 9; xx++)
                            {
                                var corner = (yy is 0 or 6) && (xx is 0 or 8);
                                if (!corner)
                                {
                                    At(x + shift + xx, y + yy, yy == 0 || xx == 0 ? stone.Shade(0.12f) : yy == 6 || xx == 8 ? stone.Shade(-0.18f) : stone);
                                }
                            }
                        }
                    }
                }
                break;
        }
    }

    /// <summary>
    /// A wall seen in 3/4 view: the cap (the top of the wall, lit, with a bright lip at its front edge), then the
    /// face with brickwork or panels, grime run down from the cap, and a dark base where it meets the floor.
    /// </summary>
    static void Wall(Canvas c, int ox, int oy, Palette pal, Rng rng, int variant)
    {
        var face = Rgba.Hex(pal.Wall);
        var cap = Rgba.Hex(pal.Cap);
        c.Rect(ox, oy, C, C, face);
        c.Gradient(ox, oy, C, 9, cap.Shade(-0.08f), cap.Shade(0.06f), 3);
        c.Noise(ox, oy, C, 8, cap, 0.06f, 0.2f, rng);
        c.Rect(ox, oy + 8, C, 1, cap.Shade(0.3f));
        c.Rect(ox, oy + 9, C, 1, face.Shade(-0.45f));
        c.Rect(ox, oy + 10, C, 1, face.Shade(-0.22f));
        if (pal.Pattern is "brick" or "rubble" or "pavement")
        {
            // bricks: each its own tone, lit along the top, shadowed along the bottom
            for (var y = 11; y < C - 2; y += 5)
            {
                var shift = (y / 5) % 2 * 6;
                for (var x = shift - 12; x < C; x += 12)
                {
                    var brick = face.Shade(rng.Range(-0.1f, 0.08f));
                    var bx = Math.Max(0, x);
                    var bw = Math.Min(x + 11, C) - bx;
                    if (bw <= 0)
                    {
                        continue;
                    }
                    c.Rect(ox + bx, oy + y, bw, 4, brick);
                    c.Rect(ox + bx, oy + y, bw, 1, brick.Shade(0.14f));
                    c.Rect(ox + bx, oy + y + 3, bw, 1, brick.Shade(-0.15f));
                }
                c.Rect(ox, oy + y + 4, C, 1, face.Shade(-0.35f));
                for (var x = shift + 11; x < C; x += 12)
                {
                    c.Rect(ox + x, oy + y, 1, 4, face.Shade(-0.35f));
                }
            }
        }
        else
        {
            // panels: seams with a lit edge, a rail and a row of rivets
            c.Gradient(ox, oy + 11, C, 19, face.Shade(0.05f), face.Shade(-0.1f), 3);
            for (var x = 0; x < C; x += 16)
            {
                c.Rect(ox + x, oy + 11, 1, 19, face.Shade(-0.3f));
                c.Rect(ox + x + 1, oy + 11, 1, 19, face.Shade(0.12f));
            }
            c.Rect(ox, oy + 24, C, 1, face.Shade(0.18f));
            c.Rect(ox, oy + 25, C, 1, face.Shade(-0.25f));
            for (var x = 4; x < C; x += 8)
            {
                c.Set(ox + x, oy + 13, face.Shade(0.3f));
            }
        }
        c.Noise(ox, oy + 11, C, 19, face, 0.05f, 0.15f, rng);
        // grime: streaks running down from the cap
        for (var k = 0; k < 3; k++)
        {
            var x = rng.Range(0, C);
            var len = rng.Range(4, 14);
            for (var y = 0; y < len; y++)
            {
                if (Canvas.Dither(x, y, 1 - y / (float)len))
                {
                    c.Set(ox + x, oy + 11 + y, Rgba.Outline.WithAlpha(60));
                }
            }
        }
        if (variant == 3)
        {
            // a pipe or cable run, with brackets
            c.Rect(ox, oy + 16, C, 3, Rgba.Hex("#2a2d3a"));
            c.Rect(ox, oy + 16, C, 1, Rgba.Hex("#6a7080"));
            c.Rect(ox, oy + 19, C, 1, Rgba.Outline.WithAlpha(120));
            c.Rect(ox + 6, oy + 15, 2, 5, Rgba.Hex("#3e4452"));
            c.Rect(ox + 22, oy + 15, 2, 5, Rgba.Hex("#3e4452"));
        }
        // the foot of the wall in shadow
        c.Rect(ox, oy + C - 3, C, 1, face.Shade(-0.3f));
        c.Rect(ox, oy + C - 2, C, 2, face.Shade(-0.5f));
    }

    static void Water(Canvas c, int ox, int oy, string biome)
    {
        var water = Rgba.Hex(biome == "sewer" ? "#2f5a45" : "#1f3550");
        c.Gradient(ox, oy, C, C, water.Shade(-0.15f), water.Shade(0.05f), 3);
        var rng = new Rng(biome, "water");
        // ripples: a lit crest with a dark trough under it; and a glint or two
        for (var i = 0; i < 6; i++)
        {
            var (x, y, w) = (rng.Range(0, 24), rng.Range(1, 30), rng.Range(4, 9));
            c.Rect(ox + x, oy + y, w, 1, water.Shade(0.3f));
            c.Rect(ox + x + 1, oy + y + 1, w - 1, 1, water.Shade(-0.25f));
        }
        c.Set(ox + rng.Range(2, 30), oy + rng.Range(2, 30), Rgba.Hex("#e8fbff"));
        c.Set(ox + rng.Range(2, 30), oy + rng.Range(2, 30), water.Shade(0.6f));
    }

    static void ExitTiles(Canvas c, int oy, Palette pal, int biome)
    {
        var floor = Rgba.Hex(pal.Floor);
        var accent = Rgba.Hex(pal.Accent);
        // door: frame in the wall with a lit panel
        var x = Sheets.ExitDoor * C;
        Wall(c, x, oy, pal, new Rng(biome, "door"), 0);
        c.Glow(x + 16, oy + 5, 9, accent, 60);
        c.Rect(x + 6, oy + 4, 20, 28, Rgba.Hex("#1b1b22"));
        c.Bevel(x + 8, oy + 6, 16, 26, Rgba.Hex("#5a4636"));
        c.Inset(x + 10, oy + 9, 12, 8, Rgba.Hex("#4a3828"));
        c.Inset(x + 10, oy + 19, 12, 10, Rgba.Hex("#4a3828"));
        c.Rect(x + 8, oy + 6, 16, 2, accent);
        c.Rect(x + 8, oy + 8, 16, 1, accent.WithAlpha(90));
        c.Rect(x + 20, oy + 17, 2, 3, Rgba.Hex("#ffd166"));
        c.Set(x + 20, oy + 17, Rgba.Hex("#fff2c8"));
        // back door: steel with hazard stripes
        x = Sheets.ExitBackdoor * C;
        Wall(c, x, oy, pal, new Rng(biome, "back"), 1);
        c.Rect(x + 7, oy + 5, 18, 27, Rgba.Hex("#1b1b22"));
        c.Bevel(x + 8, oy + 6, 16, 26, Rgba.Hex("#6c757d"));
        c.Rect(x + 8, oy + 14, 16, 1, Rgba.Hex("#4a525a"));
        c.Rect(x + 8, oy + 15, 16, 1, Rgba.Hex("#8a939b"));
        for (var i = 0; i < 16; i++)
        {
            c.Rect(x + 8 + i, oy + 26, 1, 4, Rgba.Hex((i + 0) / 3 % 2 == 0 ? "#f2b705" : "#1b1b22"));
        }
        c.Bevel(x + 19, oy + 18, 3, 4, Rgba.Hex("#c9d2e0"));
        // grate: bars over a dark hole in the floor
        x = Sheets.ExitGrate * C;
        Floor(c, x, oy, floor, pal.Pattern, new Rng(biome, "grate"));
        c.Rect(x + 4, oy + 4, 24, 24, Rgba.Outline.WithAlpha(90));
        c.Gradient(x + 6, oy + 6, 20, 20, Rgba.Hex("#000000"), Rgba.Hex("#1a2026"), 3);
        for (var i = 7; i < 26; i += 4)
        {
            c.Rect(x + i, oy + 6, 2, 20, Rgba.Hex("#5d6370"));
            c.Rect(x + i, oy + 6, 1, 20, Rgba.Hex("#8a909e"));
        }
        c.Bevel(x + 5, oy + 5, 22, 2, Rgba.Hex("#4a505e"));
        c.Rect(x + 5, oy + 5, 1, 22, Rgba.Hex("#6a7080"));
        c.Rect(x + 5, oy + 26, 22, 1, Rgba.Hex("#2a2d3a"));
        c.Rect(x + 26, oy + 5, 1, 22, Rgba.Hex("#2a2d3a"));
        // ladder
        x = Sheets.ExitLadder * C;
        Floor(c, x, oy, floor, pal.Pattern, new Rng(biome, "ladder"));
        foreach (var rail in new[] { 8, 21 })
        {
            c.Rect(x + rail + 1, oy, 3, C, Rgba.Outline.WithAlpha(80));
            c.Rect(x + rail, oy, 3, C, Rgba.Hex("#9aa4b0"));
            c.Rect(x + rail, oy, 1, C, Rgba.Hex("#d8e0ea"));
            c.Rect(x + rail + 2, oy, 1, C, Rgba.Hex("#5d6370"));
        }
        for (var y = 3; y < C; y += 6)
        {
            c.Rect(x + 11, oy + y + 2, 10, 1, Rgba.Outline.WithAlpha(80));
            c.Rect(x + 11, oy + y, 10, 1, Rgba.Hex("#e0e8f0"));
            c.Rect(x + 11, oy + y + 1, 10, 1, Rgba.Hex("#8a949e"));
        }
        // stairs
        x = Sheets.ExitStairs * C;
        // steps going down and away: each lit along its nose, darker the deeper it goes
        c.Rect(x, oy, C, C, floor.Shade(-0.5f));
        for (var i = 0; i < 6; i++)
        {
            var step = floor.Shade(-0.08f * i);
            c.Rect(x, oy + i * 5, C, 4, step);
            c.Rect(x, oy + i * 5, C, 1, step.Shade(0.3f));
            c.Rect(x, oy + i * 5 + 4, C, 1, step.Shade(-0.45f));
        }
        c.Bevel(x, oy, 3, C, Rgba.Hex("#2a2d3a"));
        c.Bevel(x + C - 3, oy, 3, C, Rgba.Hex("#2a2d3a"));
        // street / gate: an opening with chevrons pointing out
        x = Sheets.ExitStreet * C;
        Floor(c, x, oy, floor.Shade(-0.15f), pal.Pattern, new Rng(biome, "street"));
        for (var i = 0; i < 3; i++)
        {
            var arrow = accent.WithAlpha((byte)(255 - i * 60));
            c.Line(x + 8, oy + 9 + i * 7, x + 16, oy + 5 + i * 7, arrow.Shade(-0.4f));
            c.Line(x + 16, oy + 5 + i * 7, x + 24, oy + 9 + i * 7, arrow.Shade(-0.4f));
            c.Line(x + 8, oy + 8 + i * 7, x + 16, oy + 4 + i * 7, arrow);
            c.Line(x + 16, oy + 4 + i * 7, x + 24, oy + 8 + i * 7, arrow);
        }
    }

    static void Props(string path)
    {
        const int cols = 8;
        var count = Sheets.Props.Length * 2;
        var canvas = new Canvas(cols * C, (count + cols - 1) / cols * C);
        for (var i = 0; i < Sheets.Props.Length; i++)
        {
            for (var f = 0; f < 2; f++)
            {
                var index = i * 2 + f;
                var kind = Sheets.Props[i];
                var cell = new Canvas(C, C);
                var light = new Canvas(C, C);
                Prop(cell, light, kind, f, new Rng(kind));
                // counters sit side by side in a row, so they get no rim at their ends
                if (kind != "counter")
                {
                    cell.Rim(0, 0, C, C, 0.1f, -0.18f);
                }
                cell.SelOutline(0, 0, C, C, Rgba.Outline.WithAlpha(230), 0.7f);
                // light spills under the prop, onto the floor round it
                var final = new Canvas(C, C);
                final.Blit(light, 0, 0);
                final.Blit(cell, 0, 0);
                canvas.Blit(final, index % cols * C, index / cols * C);
            }
        }
        canvas.Save(path);
    }

    /// <summary>Draws one prop frame: the object into <paramref name="c"/>, any light it gives off into <paramref name="light"/>.</summary>
    static void Prop(Canvas c, Canvas light, string kind, int frame, Rng rng)
    {
        var shadow = Rgba.Outline.WithAlpha(90);
        var on = frame == 0;
        switch (kind)
        {
            case "crate":
                {
                    var wood = Rgba.Hex("#7a5a36");
                    c.Rect(5, 27, 25, 3, shadow);
                    c.Bevel(5, 13, 22, 15, wood);
                    c.Bevel(5, 7, 22, 6, wood.Shade(0.2f));
                    for (var x = 5; x < 27; x += 5)
                    {
                        c.Rect(x, 14, 1, 13, wood.Shade(-0.2f));
                    }
                    c.Line(6, 26, 25, 15, wood.Shade(-0.35f));
                    c.Line(6, 25, 25, 14, wood.Shade(0.15f));
                    foreach (var (x, y) in new[] { (5, 13), (24, 13), (5, 25), (24, 25) })
                    {
                        c.Bevel(x, y, 3, 3, Rgba.Hex("#5d6370"));
                    }
                    c.Rect(9, 9, 8, 2, Rgba.Hex("#1b1b22").WithAlpha(150));
                    break;
                }
            case "terminal":
                {
                    var screen = Rgba.Hex(on ? "#36e0ff" : "#2ab8d6");
                    light.Glow(16, 12, 14, screen, on ? (byte)70 : (byte)45);
                    c.Rect(6, 27, 21, 3, shadow);
                    c.Bevel(8, 5, 16, 23, Rgba.Hex("#2a2d3a"));
                    c.Gradient(10, 7, 12, 10, screen.Shade(0.2f), screen.Shade(-0.35f), 3);
                    for (var y = 8; y < 16; y += 2)
                    {
                        c.Rect(11, y, rng.Range(3, 10), 1, Rgba.Hex("#0d3540"));
                    }
                    c.Rect(11 + (on ? 6 : 2), 15, 2, 1, Rgba.Hex("#e8fbff"));
                    c.Bevel(9, 20, 14, 5, Rgba.Hex("#55596b"));
                    for (var x = 10; x < 22; x += 2)
                    {
                        c.Set(x, 22, Rgba.Hex("#2a2d3a"));
                    }
                    c.Set(21, 26, Rgba.Hex(on ? "#7dff9a" : "#2d6b45"));
                    break;
                }
            case "counter":
                {
                    var front = Rgba.Hex("#4a3328");
                    var top = Rgba.Hex("#8a6a4a");
                    c.Rect(0, 28, 32, 2, shadow);
                    c.Rect(0, 15, 32, 13, front);
                    for (var x = 2; x < 32; x += 8)
                    {
                        c.Inset(x, 17, 6, 9, front.Shade(-0.08f));
                    }
                    c.Rect(0, 26, 32, 2, front.Shade(-0.35f));
                    c.Rect(0, 9, 32, 6, top);
                    c.Rect(0, 9, 32, 1, top.Shade(0.35f));
                    c.Rect(0, 13, 32, 1, top.Shade(-0.15f));
                    c.Rect(0, 14, 32, 1, front.Shade(-0.5f));
                    c.Rect(rng.Range(2, 10), 11, 5, 1, top.Shade(0.2f));
                    break;
                }
            case "bed":
                {
                    c.Bevel(3, 4, 26, 26, Rgba.Hex("#3a3d46"));
                    c.Bevel(4, 5, 24, 23, Rgba.Hex("#9ec9c2"));
                    c.Bevel(6, 6, 20, 6, Rgba.Hex("#e8e6e3"));
                    c.Rect(15, 7, 1, 4, Rgba.Hex("#c8c6c3"));
                    var blanket = Rgba.Hex("#5a7aa8");
                    c.Bevel(4, 15, 24, 13, blanket);
                    c.Rect(4, 15, 24, 2, blanket.Shade(0.3f));
                    c.Line(8, 19, 14, 26, blanket.Shade(-0.2f));
                    c.Line(20, 18, 24, 25, blanket.Shade(-0.2f));
                    break;
                }
            case "sign":
                {
                    var neon = Rgba.Hex(rng.Pick(["#ff4fa3", "#36e0ff", "#ffd166", "#7dff9a"]));
                    if (on)
                    {
                        light.Glow(16, 13, 16, neon, 75);
                    }
                    c.Bevel(3, 6, 26, 14, Rgba.Hex("#1b1b22"));
                    var tube = on ? neon.Shade(0.15f) : neon.Shade(-0.45f);
                    c.Frame(4, 7, 24, 12, tube);
                    // a few glyphs in neon tube, with a white-hot core when lit
                    for (var x = 7; x < 25; x += 5)
                    {
                        var glyph = rng.Range(0, 3);
                        c.Rect(x, 10, 1, 6, tube);
                        c.Rect(x + (glyph == 0 ? 2 : 1), glyph == 1 ? 10 : 13, 2, 1, tube);
                        c.Rect(x + 2, glyph == 2 ? 10 : 12, 1, glyph == 2 ? 6 : 4, tube);
                        if (on)
                        {
                            c.Set(x, 12, Rgba.Hex("#ffffff"));
                        }
                    }
                    c.Rect(8, 20, 1, 4, Rgba.Hex("#3e4452"));
                    c.Rect(23, 20, 1, 4, Rgba.Hex("#3e4452"));
                    break;
                }
            case "wreck":
                {
                    var fire = Rgba.Hex(on ? "#ff6a1f" : "#ffb020");
                    light.Glow(25, 18, 10, fire, 70);
                    c.Ellipse(16, 25, 15, 5, shadow);
                    c.Ball(16, 18, 14, 8, Rgba.Hex("#4a4d56"), false);
                    c.Ball(14, 15, 9, 5, Rgba.Hex("#2b2d42"));
                    c.Rect(8, 13, 10, 3, Rgba.Hex("#5ae6ff").WithAlpha(140));
                    c.Line(9, 13, 13, 16, Rgba.Hex("#e8fbff").WithAlpha(180));
                    c.Line(4, 22, 28, 12, Rgba.Hex("#1b1b22"));
                    c.Line(4, 23, 28, 13, Rgba.Hex("#6a6d76"));
                    c.Ellipse(25, 19, 3, 3 + (on ? 0 : 1), fire);
                    c.Ellipse(25, 20, 1.5f, 1.5f, Rgba.Hex("#fff2a8"));
                    c.Rect(3, 20, 3, 3, Rgba.Hex("#ff3355"));
                    c.Rect(6, 24, 4, 3, Rgba.Hex("#1b1b22"));
                    c.Rect(22, 24, 4, 3, Rgba.Hex("#1b1b22"));
                    break;
                }
            case "vending":
                {
                    var glass = Rgba.Hex(on ? "#ffe8a0" : "#f2c860");
                    light.Glow(14, 13, 14, glass, on ? (byte)60 : (byte)40);
                    c.Rect(7, 28, 19, 2, shadow);
                    c.Bevel(8, 2, 16, 26, Rgba.Hex("#b3263c"));
                    c.Rect(8, 2, 16, 3, Rgba.Hex("#e8e6e3"));
                    c.Gradient(10, 6, 9, 16, glass, glass.Shade(-0.25f), 3);
                    for (var y = 8; y < 21; y += 4)
                    {
                        for (var x = 11; x < 18; x += 2)
                        {
                            c.Rect(x, y, 1, 2, Rgba.Hex(rng.Pick(["#2a6fdb", "#3a7d44", "#ff4fa3", "#e8e6e3"])));
                        }
                        c.Rect(10, y + 2, 9, 1, glass.Shade(-0.4f));
                    }
                    c.Line(11, 20, 17, 7, Rgba.Hex("#ffffff").WithAlpha(120));
                    c.Bevel(20, 8, 3, 6, Rgba.Hex("#1b1b22"));
                    c.Set(21, 9, Rgba.Hex(on ? "#7dff9a" : "#ff3355"));
                    c.Inset(10, 23, 9, 3, Rgba.Hex("#1b1b22"));
                    break;
                }
            case "plant":
                {
                    c.Ellipse(16, 29, 7, 2, shadow);
                    for (var y = 0; y < 8; y++)
                    {
                        c.Rect(11 + y / 4, 22 + y, 10 - y / 4 * 2, 1, Rgba.Hex("#7a5a36"));
                    }
                    c.Rect(10, 21, 12, 2, Rgba.Hex("#9c7a4e"));
                    var leaf = Rgba.Hex("#3a7d44");
                    foreach (var (x, y, r) in new[] { (12f, 16f, 5f), (20f, 17f, 5f), (16f, 11f, 6f), (11f, 9f, 3.5f), (21f, 10f, 4f), (16f, 18f, 4f) })
                    {
                        c.Ball(x, y + (on ? 0 : 0.5f), r, r, leaf, false);
                    }
                    c.Set(14, 8, leaf.Shade(0.5f));
                    c.Set(19, 12, leaf.Shade(0.5f));
                    break;
                }
            case "table":
                {
                    var wood = Rgba.Hex("#6b4a3a");
                    c.Rect(5, 27, 22, 2, shadow);
                    c.Bevel(6, 19, 3, 9, wood.Shade(-0.3f));
                    c.Bevel(23, 19, 3, 9, wood.Shade(-0.3f));
                    c.Rect(4, 10, 24, 8, wood.Shade(0.15f));
                    c.Rect(4, 10, 24, 1, wood.Shade(0.4f));
                    c.Rect(4, 17, 24, 3, wood.Shade(-0.25f));
                    c.Rect(rng.Range(6, 12), 12, 6, 1, wood.Shade(0.3f));
                    // a mug and a scatter of cards or chips
                    c.Bevel(19, 9, 4, 5, Rgba.Hex("#e8e6e3"));
                    c.Set(23, 11, Rgba.Hex("#c8c6c3"));
                    c.Rect(8, 13, 3, 2, Rgba.Hex("#ffd166"));
                    break;
                }
            case "chair":
                {
                    var seat = Rgba.Hex("#9c4e4e");
                    c.Ellipse(16, 28, 7, 1.5f, shadow);
                    c.Bevel(10, 6, 12, 8, seat.Shade(-0.15f));
                    c.Rect(11, 9, 10, 1, seat.Shade(-0.35f));
                    c.Bevel(9, 15, 14, 6, seat);
                    c.Rect(10, 21, 2, 7, Rgba.Hex("#3a2020"));
                    c.Rect(20, 21, 2, 7, Rgba.Hex("#3a2020"));
                    c.Rect(10, 21, 12, 1, Rgba.Hex("#2a1818"));
                    break;
                }
            case "barrel":
                {
                    var steel = Rgba.Hex("#3a6b8a");
                    c.Ellipse(16, 28, 9, 2.5f, shadow);
                    // a cylinder: lit at the left, dark at the right, in bands
                    for (var x = 8; x < 24; x++)
                    {
                        var band = (x - 8) switch
                        {
                            < 2 => 0.05f,
                            < 5 => 0.22f,
                            < 10 => 0,
                            < 13 => -0.18f,
                            _ => -0.35f,
                        };
                        c.Rect(x, 9, 1, 18, steel.Shade(band));
                    }
                    foreach (var y in new[] { 13, 21 })
                    {
                        c.Rect(8, y, 16, 1, steel.Shade(0.35f));
                        c.Rect(8, y + 1, 16, 1, steel.Shade(-0.45f));
                    }
                    c.Ellipse(16, 9, 8, 3, steel.Shade(0.15f));
                    c.Ellipse(16, 9, 6, 2, steel.Shade(-0.3f));
                    c.Rect(11, 16, 5, 3, Rgba.Hex("#f2b705"));
                    c.Set(13, 17, Rgba.Hex("#1b1b22"));
                    break;
                }
            case "dumpster":
                {
                    var green = Rgba.Hex("#2d5e33");
                    c.Rect(1, 28, 30, 2, shadow);
                    c.Bevel(2, 10, 28, 17, green);
                    for (var x = 6; x < 28; x += 6)
                    {
                        c.Rect(x, 12, 1, 13, green.Shade(-0.3f));
                        c.Rect(x + 1, 12, 1, 13, green.Shade(0.15f));
                    }
                    c.Bevel(1, 6, 30, 5, Rgba.Hex("#3a7d44"));
                    c.Rect(1, 6, 30, 1, Rgba.Hex("#6aad74"));
                    c.Rect(12, 16, 8, 4, Rgba.Hex("#e8e6e3").WithAlpha(150));
                    c.Rect(4, 27, 3, 3, Rgba.Hex("#1b1b22"));
                    c.Rect(25, 27, 3, 3, Rgba.Hex("#1b1b22"));
                    c.Rect(20, 4, 6, 2, Rgba.Hex("#c8b89a"));
                    break;
                }
            case "shelf":
                {
                    var wood = Rgba.Hex("#4a3a2e");
                    c.Bevel(3, 2, 26, 27, wood);
                    c.Rect(5, 4, 22, 23, wood.Shade(-0.35f));
                    for (var y = 4; y < 28; y += 8)
                    {
                        for (var x = 5; x < 27; x += 4)
                        {
                            var h = 6 - rng.Range(0, 3);
                            c.Bevel(x, y + 6 - h, 3, h, Rgba.Hex(rng.Pick(["#ff4fa3", "#36e0ff", "#ffd166", "#e8e6e3", "#7dff9a", "#b3263c"])), 0.3f, -0.3f);
                        }
                        c.Rect(4, y + 6, 24, 2, Rgba.Hex("#6b5a48"));
                        c.Rect(4, y + 6, 24, 1, Rgba.Hex("#8a7a68"));
                    }
                    break;
                }
            case "couch":
                {
                    var fabric = Rgba.Hex("#7a4e8a");
                    c.Rect(2, 27, 28, 2, shadow);
                    c.Bevel(2, 8, 28, 9, fabric.Shade(-0.2f));
                    c.Bevel(5, 16, 11, 9, fabric);
                    c.Bevel(16, 16, 11, 9, fabric);
                    c.Bevel(1, 11, 5, 15, fabric.Shade(-0.3f));
                    c.Bevel(26, 11, 5, 15, fabric.Shade(-0.3f));
                    c.Rect(9, 11, 6, 1, fabric.Shade(-0.4f));
                    c.Rect(18, 11, 6, 1, fabric.Shade(-0.4f));
                    break;
                }
            case "debris":
                {
                    for (var i = 0; i < 9; i++)
                    {
                        var (x, y, w, h) = (rng.Range(3, 23), rng.Range(10, 25), rng.Range(3, 8), rng.Range(3, 5));
                        c.Rect(x + 1, y + 1, w, h, shadow);
                        c.Bevel(x, y, w, h, Rgba.Hex(rng.Pick(["#4d4a47", "#6e6a65", "#5b5752", "#8a8f99"])));
                    }
                    c.Line(5, 25, 20, 16, Rgba.Hex("#8a5a3a"));
                    c.Line(5, 24, 20, 15, Rgba.Hex("#b07a52"));
                    break;
                }
            case "fire":
                {
                    var lift = on ? 0 : 2;
                    light.Glow(16, 20, 15, Rgba.Hex("#ff8a30"), on ? (byte)85 : (byte)70);
                    c.Rect(8, 27, 16, 3, Rgba.Hex("#3b2a20"));
                    c.Rect(8, 27, 16, 1, Rgba.Hex("#5a4030"));
                    c.Line(7, 29, 24, 26, Rgba.Hex("#4a3426"));
                    // tongues of flame, hottest at the core
                    c.Ellipse(16, 21 - lift, 8, 9, Rgba.Hex("#e8401f"));
                    c.Ellipse(12 + lift, 16 - lift, 3, 6, Rgba.Hex("#e8401f"));
                    c.Ellipse(20 - lift, 15, 2.5f, 6, Rgba.Hex("#e8401f"));
                    c.Ellipse(16, 22 - lift, 5.5f, 7, Rgba.Hex("#ff8a30"));
                    c.Ellipse(16, 24 - lift / 2, 3.5f, 4.5f, Rgba.Hex("#ffd166"));
                    c.Ellipse(15 + lift, 25, 1.5f, 2.5f, Rgba.Hex("#fff8d0"));
                    c.Set(10 + lift * 2, 8 + lift, Rgba.Hex("#ffd166"));
                    break;
                }
            case "pipe":
                {
                    var metal = Rgba.Hex("#55596b");
                    c.Rect(2, 23, 28, 2, shadow);
                    // a horizontal cylinder: lit along the top, dark underneath
                    foreach (var (y, band) in new[] { (12, 0.2f), (13, 0.4f), (14, 0.15f), (15, 0f), (16, 0f), (17, 0f), (18, -0.15f), (19, -0.3f), (20, -0.45f), (21, -0.45f) })
                    {
                        c.Rect(2, y, 28, 1, metal.Shade(band));
                    }
                    foreach (var x in new[] { 8, 22 })
                    {
                        c.Bevel(x, 10, 4, 14, Rgba.Hex("#3e4452"));
                        c.Set(x + 1, 12, Rgba.Hex("#8a909e"));
                        c.Set(x + 1, 21, Rgba.Hex("#8a909e"));
                    }
                    c.Rect(15, 17, 4, 1, Rgba.Hex("#7a4a2a"));
                    if (!on)
                    {
                        c.Ellipse(17, 8, 4, 3, Rgba.Hex("#e8e6e3").WithAlpha(80));
                        c.Ellipse(19, 4, 3, 2, Rgba.Hex("#e8e6e3").WithAlpha(50));
                    }
                    break;
                }
            case "safe":
                {
                    var steel = Rgba.Hex("#3e4452");
                    c.Rect(5, 28, 22, 2, shadow);
                    c.Bevel(6, 5, 20, 23, steel);
                    c.Inset(8, 7, 16, 19, steel.Shade(0.05f));
                    c.Ball(16, 16, 5, 5, Rgba.Hex("#9aa4b0"));
                    c.Ellipse(16, 16, 2, 2, Rgba.Hex("#2a2d3a"));
                    for (var k = 0; k < 8; k++)
                    {
                        var a = k * MathF.PI / 4;
                        c.Set((int)(16 + MathF.Cos(a) * 4), (int)(16 + MathF.Sin(a) * 4), Rgba.Hex("#5d6370"));
                    }
                    c.Bevel(20, 14, 3, 6, Rgba.Hex("#c9d2e0"));
                    var led = Rgba.Hex(on ? "#ff3355" : "#7dff9a");
                    light.Glow(21, 10, 3, led, 90);
                    c.Set(21, 10, led);
                    break;
                }
        }
    }

    static void Decals(string path)
    {
        const int cols = 8;
        var canvas = new Canvas(cols * C, (Sheets.DecalCount + cols - 1) / cols * C);
        for (var i = 0; i < Sheets.DecalCount; i++)
        {
            var cell = new Canvas(C, C);
            var rng = new Rng("decal", i);
            switch (i)
            {
                case < Sheets.Cracks:
                    // a stain: dithered, densest in the middle
                    {
                        var (sx, sy, r) = (rng.Range(10, 22), rng.Range(10, 22), rng.Range(7, 12));
                        for (var py = 0; py < C; py++)
                        {
                            for (var px = 0; px < C; px++)
                            {
                                var d = MathF.Sqrt((px - sx) * (px - sx) + (py - sy) * (py - sy) * 1.4f) / r;
                                if (d < 1 && Canvas.Dither(px, py, (1 - d) * 0.8f))
                                {
                                    cell.Set(px, py, Rgba.Hex("#000000").WithAlpha(45));
                                }
                            }
                        }
                    }
                    break;
                case < Sheets.Graffiti:
                    var (x, y) = (rng.Range(4, 28), rng.Range(4, 28));
                    for (var k = 0; k < 12; k++)
                    {
                        var (nx, ny) = (Math.Clamp(x + rng.Range(-5, 6), 0, 31), Math.Clamp(y + rng.Range(-5, 6), 0, 31));
                        cell.Line(x, y + 1, nx, ny + 1, Rgba.Hex("#ffffff").WithAlpha(25));
                        cell.Line(x, y, nx, ny, Rgba.Hex("#000000").WithAlpha(120));
                        (x, y) = rng.Chance(0.3) ? (rng.Range(4, 28), rng.Range(4, 28)) : (nx, ny);
                    }
                    break;
                case < Sheets.Puddle:
                    var paint = Rgba.Hex(rng.Pick(["#ff4fa3", "#36e0ff", "#ffd166", "#7dff9a", "#ffffff", "#ff3355"])).WithAlpha(200);
                    var gx = 4;
                    for (var k = 0; k < 4; k++)
                    {
                        var h = rng.Range(5, 9);
                        cell.Line(gx, 18, gx + rng.Range(1, 4), 18 - h, paint);
                        cell.Line(gx + 2, 18 - h, gx + 4, 18, paint);
                        gx += 6;
                    }
                    cell.Line(3, 21, 28, 20 + rng.Range(-2, 3), paint);
                    break;
                case < Sheets.Trash:
                    {
                        var (rx, ry) = (rng.Range(8, 13), rng.Range(4, 7));
                        cell.Ellipse(16, 18, rx, ry, Rgba.Hex("#0d1420").WithAlpha(90));
                        cell.Ellipse(16, 17.5f, rx - 1, ry - 1, Rgba.Hex("#5a7aa8").WithAlpha(80));
                        cell.Ellipse(14, 16.5f, rx * 0.5f, ry * 0.4f, Rgba.Hex("#a8c8f0").WithAlpha(60));
                        cell.Rect(10, 16, 6, 1, Rgba.Hex("#ffffff").WithAlpha(110));
                        cell.Rect(19, 19, 3, 1, Rgba.Hex("#ff4fa3").WithAlpha(90));
                    }
                    break;
                case < Sheets.Neon:
                    // a couple of crumpled papers, a can, a butt or two: muted, each with a little shadow
                    for (var k = 0; k < 3; k++)
                    {
                        var (tx, ty) = (rng.Range(4, 26), rng.Range(10, 27));
                        switch (rng.Range(0, 3))
                        {
                            case 0:
                                cell.Rect(tx, ty + 2, 4, 1, Rgba.Hex("#000000").WithAlpha(70));
                                cell.Ball(tx + 2, ty + 1, 2.2f, 1.8f, Rgba.Hex("#a8a294"), false);
                                break;
                            case 1:
                                var can = Rgba.Hex(rng.Pick(["#8a3040", "#3a5a8a", "#4a6a40"]));
                                cell.Rect(tx, ty + 2, 4, 1, Rgba.Hex("#000000").WithAlpha(70));
                                cell.Rect(tx, ty, 4, 2, can);
                                cell.Rect(tx, ty, 4, 1, can.Shade(0.3f));
                                cell.Set(tx + 3, ty, Rgba.Hex("#9aa4b0"));
                                break;
                            default:
                                cell.Rect(tx, ty, 2, 1, Rgba.Hex("#c8b89a").WithAlpha(200));
                                cell.Set(tx + 2, ty, Rgba.Hex("#a0602a").WithAlpha(200));
                                break;
                        }
                    }
                    break;
                case < Sheets.Blood:
                    var neon = Rgba.Hex(new[] { "#ff4fa3", "#36e0ff", "#ffd166", "#7dff9a" }[i - Sheets.Neon]);
                    cell.Rect(2, 14, 28, 2, neon);
                    cell.Rect(2, 12, 28, 6, neon.WithAlpha(60));
                    break;
                case < Sheets.Scorch:
                    for (var k = 0; k < 6; k++)
                    {
                        cell.Ellipse(rng.Range(8, 24), rng.Range(10, 24), rng.Range(1, 5), rng.Range(1, 4), Rgba.Hex("#7a1020").WithAlpha(200));
                    }
                    break;
                default:
                    // a scorch: black at the heart, dithering out to nothing, with soot streaks thrown outward
                    {
                        var (rx, ry) = (rng.Range(10, 14), rng.Range(7, 11));
                        for (var py = 0; py < C; py++)
                        {
                            for (var px = 0; px < C; px++)
                            {
                                var d = MathF.Sqrt(MathF.Pow((px - 16) / (float)rx, 2) + MathF.Pow((py - 16) / (float)ry, 2));
                                if (d < 1 && Canvas.Dither(px, py, 1.15f - d))
                                {
                                    cell.Set(px, py, Rgba.Hex("#0a0806").WithAlpha((byte)(70 + (1 - d) * 120)));
                                }
                            }
                        }
                        for (var k = 0; k < 6; k++)
                        {
                            var a = k * MathF.PI / 3 + rng.Range(-0.3f, 0.3f);
                            cell.Line(16, 16, (int)(16 + MathF.Cos(a) * (rx + 2)), (int)(16 + MathF.Sin(a) * (ry + 2)), Rgba.Hex("#0a0806").WithAlpha(60));
                        }
                    }
                    break;
            }
            canvas.Blit(cell, i % cols * C, i / cols * C);
        }
        canvas.Save(path);
    }

    static void Fx(string path)
    {
        const int cols = 8;
        var canvas = new Canvas(cols * C, (Sheets.FxCount + cols - 1) / cols * C);
        void Cell(int i, Action<Canvas> draw)
        {
            var cell = new Canvas(C, C);
            draw(cell);
            canvas.Blit(cell, i % cols * C, i / cols * C);
        }
        for (var f = 0; f < 2; f++)
        {
            var size = 5 + f * 3;
            Cell(Sheets.FxMuzzle + f, c =>
            {
                c.Glow(16, 16, size + 3, Rgba.Hex("#ffb020"), 70);
                c.Line(16 - size - 2, 16, 16 + size + 2, 16, Rgba.Hex("#ffd166"));
                c.Line(16, 16 - size / 2 - 1, 16, 16 + size / 2 + 1, Rgba.Hex("#ffd166"));
                c.Line(16 - size / 2, 16 - size / 2, 16 + size / 2, 16 + size / 2, Rgba.Hex("#ffb020").WithAlpha(200));
                c.Line(16 - size / 2, 16 + size / 2, 16 + size / 2, 16 - size / 2, Rgba.Hex("#ffb020").WithAlpha(200));
                c.Ellipse(16, 16, size / 2f, size / 4f + 1, Rgba.Hex("#fff8d8"));
            });
            Cell(Sheets.FxSpark + f, c =>
            {
                var rng = new Rng("spark", f);
                for (var k = 0; k < 8; k++)
                {
                    c.Line(16, 16, 16 + rng.Range(-9, 10), 16 + rng.Range(-9, 10), Rgba.Hex(k % 2 == 0 ? "#ffd166" : "#ffffff"));
                }
            });
        }
        for (var f = 0; f < 6; f++)
        {
            var r = 4 + f * 2.5f;
            var fade = (byte)(255 - f * 35);
            Cell(Sheets.FxExplosion + f, c =>
            {
                c.Glow(16, 16, r + 3, Rgba.Hex("#ff6a1f"), (byte)(fade / 3));
                var erng = new Rng("boom", f);
                for (var k = 0; k < 5; k++)
                {
                    var (bx, by) = (16 + erng.Range(-r * 0.5f, r * 0.5f), 16 + erng.Range(-r * 0.5f, r * 0.5f));
                    c.Ball(bx, by, r * 0.55f, r * 0.55f, Rgba.Hex(f > 2 ? "#5a4a46" : "#ff6a1f").WithAlpha(fade), false);
                }
                c.Ball(16, 15, r * 0.5f, r * 0.5f, Rgba.Hex(f > 3 ? "#3a3d46" : "#ffd166").WithAlpha(fade));
                if (f < 2)
                {
                    c.Ellipse(16, 15, r * 0.25f, r * 0.25f, Rgba.Hex("#ffffff"));
                }
            });
        }
        for (var f = 0; f < 4; f++)
        {
            Cell(Sheets.FxSmoke + f, c =>
            {
                var a = (byte)(180 - f * 40);
                c.Ball(14, 19 - f * 3, 4 + f * 1.5f, 3.5f + f * 1.5f, Rgba.Hex("#6e6a65").WithAlpha(a), false);
                c.Ball(19, 17 - f * 3, 3.5f + f * 1.5f, 3 + f * 1.5f, Rgba.Hex("#7e7a75").WithAlpha(a), false);
            });
        }
        Cell(Sheets.FxTracer, c =>
        {
            c.Rect(10, 15, 12, 2, Rgba.Hex("#ffb020").WithAlpha(90));
            c.Rect(13, 15, 6, 2, Rgba.Hex("#fff2a8"));
            c.Rect(17, 15, 2, 2, Rgba.Hex("#ffffff"));
        });
        Cell(Sheets.FxSplat, c =>
        {
            c.Ball(16, 16, 5, 4, Rgba.Hex("#b3263c"));
            c.Ball(10.5f, 12.5f, 1.5f, 1.5f, Rgba.Hex("#b3263c"), false);
            c.Ball(22, 19.5f, 1.5f, 1.5f, Rgba.Hex("#b3263c"), false);
            c.Set(20, 11, Rgba.Hex("#8a1a2c"));
        });
        Cell(Sheets.FxRing, c =>
        {
            c.Ellipse(16, 26, 12, 5, Rgba.Hex("#ffd166").WithAlpha(220));
            c.EraseEllipse(16, 26, 10, 3.5f);
        });
        Cell(Sheets.FxReticle, c =>
        {
            var red = Rgba.Hex("#ff3355");
            c.Frame(4, 4, 24, 24, red.WithAlpha(120));
            c.Rect(4, 4, 6, 2, red);
            c.Rect(4, 4, 2, 6, red);
            c.Rect(22, 4, 6, 2, red);
            c.Rect(26, 4, 2, 6, red);
            c.Rect(4, 26, 6, 2, red);
            c.Rect(4, 22, 2, 6, red);
            c.Rect(22, 26, 6, 2, red);
            c.Rect(26, 22, 2, 6, red);
        });
        Cell(Sheets.FxMarker, c =>
        {
            c.Line(10, 6, 16, 14, Rgba.Hex("#7dff9a"));
            c.Line(22, 6, 16, 14, Rgba.Hex("#7dff9a"));
            c.Line(10, 7, 16, 15, Rgba.Hex("#7dff9a"));
            c.Line(22, 7, 16, 15, Rgba.Hex("#7dff9a"));
        });
        Cell(Sheets.FxInteract, c =>
        {
            c.Ellipse(16, 12, 7, 7, Rgba.Hex("#1b1b22").WithAlpha(200));
            c.Rect(15, 7, 3, 7, Rgba.Hex("#ffd166"));
            c.Rect(15, 15, 3, 2, Rgba.Hex("#ffd166"));
        });
        canvas.Save(path);
    }
}
