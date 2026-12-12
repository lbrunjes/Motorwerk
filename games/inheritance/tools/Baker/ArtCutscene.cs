namespace Inheritance.Baker;

/// <summary>
/// The cutscene art: three sky layers (far skyline, mid towers, near rooftops) and a street, each lit, blacked out
/// and at dawn; Aurum Tower (intact, hit, burning, fallen); the attacker's tower for the endings; the air car, an
/// unmarked gunship and a missile.
/// </summary>
static partial class Art
{
    const int SW = Sheets.SkyW, SH = Sheets.SkyH;

    static void Cutscene(string dir)
    {
        Layered(Path.Combine(dir, "sky_far.png"), SkyFar);
        Layered(Path.Combine(dir, "sky_mid.png"), SkyMid);
        Layered(Path.Combine(dir, "sky_near.png"), SkyNear);
        Layered(Path.Combine(dir, "street.png"), Street);
        Strip(Path.Combine(dir, "tower.png"), Sheets.TowerW, Sheets.TowerH, Sheets.TowerFrames, AurumTower);
        Strip(Path.Combine(dir, "vanta.png"), Sheets.TowerW, Sheets.TowerH, 4, VantaTower);
        Strip(Path.Combine(dir, "aircar.png"), Sheets.AircarW, Sheets.AircarH, Sheets.AircarFrames, Aircar);
        Strip(Path.Combine(dir, "gunship.png"), Sheets.GunshipW, Sheets.GunshipH, Sheets.GunshipFrames, Gunship);
        Strip(Path.Combine(dir, "missile.png"), 16, 8, 2, Missile);
    }

    /// <summary>A sheet of one sky-sized frame per light (lit, dark, dawn).</summary>
    static void Layered(string path, Action<Canvas, int> draw) => Strip(path, SW, SH, Sheets.SkyFrames, draw);

    /// <summary>A horizontal strip of frames, each drawn on its own canvas.</summary>
    static void Strip(string path, int w, int h, int frames, Action<Canvas, int> draw)
    {
        var sheet = new Canvas(w * frames, h);
        for (var f = 0; f < frames; f++)
        {
            var cell = new Canvas(w, h);
            draw(cell, f);
            sheet.Blit(cell, f * w, 0);
        }
        sheet.Save(path);
    }

    static (Rgba Top, Rgba Mid, Rgba Horizon) SkyColors(int f) => f switch
    {
        Sheets.SkyLit => (Rgba.Hex("#07051a"), Rgba.Hex("#1e1034"), Rgba.Hex("#7a2d42")),
        Sheets.SkyDark => (Rgba.Hex("#030209"), Rgba.Hex("#0a0716"), Rgba.Hex("#221320")),
        _ => (Rgba.Hex("#2c3c6e"), Rgba.Hex("#a8607a"), Rgba.Hex("#ffb27a")),
    };

    /// <summary>How likely a window is to be lit: the city by night, blacked out (a few on generators), at dawn.</summary>
    static double LitChance(int f) => f switch
    {
        Sheets.SkyLit => 0.42,
        Sheets.SkyDark => 0.015,
        _ => 0.1,
    };

    static Rgba WindowColor(Rng rng, int f) => f == Sheets.SkyDark
        ? Rgba.Hex("#ff9a50")
        : Rgba.Hex(rng.Chance(0.75) ? rng.Pick(["#ffd9a0", "#ffd166", "#ffe8c0"]) : rng.Pick(["#5ae6ff", "#ff4fa3"]));

    /// <summary>A rectangle drawn twice, a screen-width apart, so a layer can scroll and wrap round.</summary>
    static void WrapRect(Canvas c, int x, int y, int w, int h, Rgba col)
    {
        c.Rect(x, y, w, h, col);
        c.Rect(x - SW, y, w, h, col);
    }

    static void SkyFar(Canvas c, int f)
    {
        var (top, mid, horizon) = SkyColors(f);
        c.Gradient(0, 0, SW, SH * 3 / 5, top, mid, 6);
        c.Gradient(0, SH * 3 / 5, SW, SH - SH * 3 / 5, mid, horizon, 5);
        var rng = new Rng("sky", "far");
        // with the city dark the stars come out; by night the glow hides all but the brightest
        for (var i = 0; i < (f == Sheets.SkyDark ? 220 : f == Sheets.SkyLit ? 25 : 0); i++)
        {
            var (x, y) = (rng.Range(0, SW), rng.Range(0, SH / 2));
            c.Set(x, y, Rgba.Hex("#ffffff").WithAlpha((byte)rng.Range(60, 230)));
        }
        if (f == Sheets.SkyDawn)
        {
            c.Glow(SW * 0.68f, SH - 40, 150, Rgba.Hex("#ffd9a0"), 90);
            c.Ball(SW * 0.68f, SH - 60, 22, 22, Rgba.Hex("#fff2c8"), false);
        }
        else
        {
            c.Glow(110, 70, 40, Rgba.Hex("#c8d8ff"), f == Sheets.SkyDark ? (byte)60 : (byte)30);
            c.Ball(110, 70, 14, 14, Rgba.Hex("#e8ecf4"), false);
            c.EraseEllipse(116, 66, 12, 12);
            c.Ellipse(116, 66, 12, 12, top.Shade(0.05f));
        }
        // smog bands
        foreach (var (y, h) in new[] { (SH / 3, 18), (SH / 2, 26), (SH * 2 / 3, 14) })
        {
            for (var yy = 0; yy < h; yy++)
            {
                for (var x = 0; x < SW; x++)
                {
                    if (Canvas.Dither(x, y + yy, 0.35f * MathF.Sin(yy / (float)h * MathF.PI)))
                    {
                        c.Set(x, y + yy, horizon.WithAlpha(70));
                    }
                }
            }
        }
        // the far skyline
        rng = new Rng("sky", "far", "towers");
        var body = f == Sheets.SkyDawn ? Rgba.Hex("#4a4a6e") : Rgba.Hex("#151228");
        for (var x = 0; x < SW;)
        {
            var w = rng.Range(14, 40);
            var h = rng.Range(70, 230);
            var b = body.Shade(rng.Range(-0.15f, 0.12f));
            WrapRect(c, x, SH - h, w, h, b);
            var wr = new Rng("sky", "far", x, f);
            for (var wy = SH - h + 5; wy < SH - 3; wy += 5)
            {
                for (var wx = x + 2; wx < x + w - 2; wx += 4)
                {
                    if (wr.Chance(LitChance(f)))
                    {
                        WrapRect(c, wx, wy, 2, 2, WindowColor(wr, f).WithAlpha((byte)wr.Range(110, 230)));
                    }
                }
            }
            if (h > 170 && f != Sheets.SkyDark)
            {
                WrapRect(c, x + w / 2, SH - h - 6, 1, 6, b);
                WrapRect(c, x + w / 2, SH - h - 7, 1, 1, Rgba.Hex("#ff3355"));
            }
            x += w + rng.Range(0, 5);
        }
    }

    static void SkyMid(Canvas c, int f)
    {
        var rng = new Rng("sky", "mid");
        var body = f == Sheets.SkyDawn ? Rgba.Hex("#3a3550") : Rgba.Hex("#100d1e");
        var rim = f switch
        {
            Sheets.SkyLit => Rgba.Hex("#ff4fa3").WithAlpha(120),
            Sheets.SkyDark => Rgba.Hex("#3a3a5a").WithAlpha(80),
            _ => Rgba.Hex("#ffc890").WithAlpha(170),
        };
        for (var x = 0; x < SW;)
        {
            var w = rng.Range(46, 92);
            var h = rng.Range(120, 250);
            var b = body.Shade(rng.Range(-0.1f, 0.1f));
            // setbacks: the tower narrows as it rises
            var tiers = rng.Range(1, 4);
            for (var k = 0; k < tiers; k++)
            {
                var inset = k * w / 7;
                var top = SH - h + (tiers - 1 - k) * 24;
                WrapRect(c, x + inset, top, w - inset * 2, SH - top, b);
                WrapRect(c, x + inset, top, w - inset * 2, 1, rim);
            }
            WrapRect(c, x, SH - h + (tiers - 1) * 24, 1, h, rim);
            // windows in bands with mullions
            var wr = new Rng("sky", "mid", x, f);
            for (var wy = SH - h + 6; wy < SH - 4; wy += 7)
            {
                for (var wx = x + 4; wx < x + w - 4; wx += 5)
                {
                    if (wr.Chance(LitChance(f)))
                    {
                        WrapRect(c, wx, wy, 3, 4, WindowColor(wr, f).WithAlpha((byte)wr.Range(140, 240)));
                    }
                    else
                    {
                        WrapRect(c, wx, wy, 3, 4, b.Shade(f == Sheets.SkyDawn ? 0.15f : 0.08f));
                    }
                }
            }
            // rooftop kit: a water tank, an antenna, or a dish
            var roof = SH - h;
            switch (rng.Range(0, 3))
            {
                case 0:
                    WrapRect(c, x + 8, roof - 12, 14, 10, b.Shade(0.05f));
                    WrapRect(c, x + 9, roof - 3, 2, 3, b);
                    WrapRect(c, x + 19, roof - 3, 2, 3, b);
                    break;
                case 1:
                    WrapRect(c, x + w / 2, roof - 28, 2, 28, b);
                    WrapRect(c, x + w / 2 - 4, roof - 18, 10, 1, b);
                    if (f != Sheets.SkyDark)
                    {
                        WrapRect(c, x + w / 2, roof - 29, 2, 2, Rgba.Hex("#ff3355"));
                    }
                    break;
                default:
                    WrapRect(c, x + w - 18, roof - 8, 10, 8, b.Shade(0.05f));
                    WrapRect(c, x + w - 20, roof - 12, 6, 4, b.Shade(0.1f));
                    break;
            }
            // a billboard on one tower in three
            if (rng.Chance(0.35))
            {
                var neon = Rgba.Hex(rng.Pick(["#ff4fa3", "#36e0ff", "#ffd166", "#7dff9a"]));
                var (bx, by, bw, bh) = (x + 6, SH - h + 20, w - 12, 22);
                WrapRect(c, bx - 1, by - 1, bw + 2, bh + 2, Rgba.Hex("#05040a"));
                var lit = f == Sheets.SkyLit;
                WrapRect(c, bx, by, bw, bh, lit ? neon.Shade(-0.55f) : Rgba.Hex("#16141e"));
                var gr = new Rng("billboard", x);
                for (var gx = bx + 3; gx < bx + bw - 5; gx += 6)
                {
                    WrapRect(c, gx, by + 5, 4, gr.Range(4, 13), lit ? neon : Rgba.Hex("#22202a"));
                }
                if (lit)
                {
                    c.Glow(bx + bw / 2f, by + bh / 2f, bw * 0.8f, neon, 50);
                }
            }
            x += w + rng.Range(4, 26);
        }
    }

    static void SkyNear(Canvas c, int f)
    {
        var rng = new Rng("sky", "near");
        var body = f == Sheets.SkyDawn ? Rgba.Hex("#1e1a2a") : Rgba.Hex("#08060f");
        var rim = f switch
        {
            Sheets.SkyLit => Rgba.Hex("#36e0ff").WithAlpha(150),
            Sheets.SkyDark => Rgba.Hex("#2a2a40").WithAlpha(120),
            _ => Rgba.Hex("#ffb27a").WithAlpha(200),
        };
        for (var x = 0; x < SW;)
        {
            var w = rng.Range(60, 130);
            var h = rng.Range(40, 120);
            var roof = SH - h;
            WrapRect(c, x, roof, w, h, body);
            WrapRect(c, x, roof, w, 1, rim);
            // a parapet rail
            for (var px = x; px < x + w; px += 6)
            {
                WrapRect(c, px, roof - 6, 1, 6, body);
            }
            WrapRect(c, x, roof - 6, w, 1, body);
            switch (rng.Range(0, 4))
            {
                case 0:
                    // a water tower on legs
                    WrapRect(c, x + 14, roof - 34, 20, 20, body);
                    WrapRect(c, x + 12, roof - 38, 24, 5, body);
                    WrapRect(c, x + 16, roof - 14, 2, 14, body);
                    WrapRect(c, x + 30, roof - 14, 2, 14, body);
                    WrapRect(c, x + 14, roof - 34, 1, 20, rim);
                    break;
                case 1:
                    // a lit rooftop sign
                    var neon = Rgba.Hex(rng.Pick(["#ff4fa3", "#36e0ff", "#ffd166"]));
                    WrapRect(c, x + 10, roof - 26, 3, 20, body);
                    WrapRect(c, x + w - 14, roof - 26, 3, 20, body);
                    WrapRect(c, x + 6, roof - 40, w - 12, 15, Rgba.Hex("#05040a"));
                    if (f == Sheets.SkyLit)
                    {
                        c.Glow(x + w / 2f, roof - 33, w / 2f, neon, 60);
                        for (var gx = x + 10; gx < x + w - 12; gx += 7)
                        {
                            WrapRect(c, gx, roof - 37, 4, 9, neon);
                            WrapRect(c, gx + 1, roof - 35, 2, 5, neon.Shade(0.5f));
                        }
                    }
                    break;
                case 2:
                    // vents and an AC unit
                    WrapRect(c, x + 8, roof - 16, 22, 12, body);
                    WrapRect(c, x + 36, roof - 24, 4, 20, body);
                    WrapRect(c, x + 34, roof - 26, 8, 3, body);
                    WrapRect(c, x + 8, roof - 16, 22, 1, rim);
                    break;
                default:
                    // a mast with a blinking light
                    WrapRect(c, x + w / 3, roof - 50, 2, 50, body);
                    for (var k = 0; k < 4; k++)
                    {
                        WrapRect(c, x + w / 3 - 3 + k % 2, roof - 44 + k * 10, 8 - k % 2 * 2, 1, body);
                    }
                    if (f != Sheets.SkyDark)
                    {
                        WrapRect(c, x + w / 3, roof - 52, 2, 2, Rgba.Hex("#ff3355"));
                    }
                    break;
            }
            // a few windows lit below the roofline
            var wr = new Rng("sky", "near", x, f);
            for (var wy = roof + 14; wy < SH - 6; wy += 16)
            {
                for (var wx = x + 8; wx < x + w - 10; wx += 14)
                {
                    if (wr.Chance(LitChance(f) * 0.8))
                    {
                        WrapRect(c, wx, wy, 6, 8, WindowColor(wr, f).WithAlpha(200));
                        WrapRect(c, wx + 3, wy, 1, 8, body);
                    }
                }
            }
            x += w + rng.Range(0, 30);
        }
    }

    /// <summary>The death scene's backdrop: a street at night in the rain, at ground level, wet and reflecting the neon.</summary>
    static void Street(Canvas c, int f)
    {
        var (top, mid, _) = SkyColors(f == Sheets.SkyDawn ? Sheets.SkyDawn : Sheets.SkyDark);
        c.Gradient(0, 0, SW, 120, top, mid, 4);
        var rng = new Rng("street");
        var wall = f == Sheets.SkyDawn ? Rgba.Hex("#3a3448") : Rgba.Hex("#1a1626");
        // shopfronts along the far side
        for (var x = 0; x < SW;)
        {
            var w = rng.Range(90, 150);
            var h = rng.Range(170, 240);
            var b = wall.Shade(rng.Range(-0.12f, 0.1f));
            c.Rect(x, 250 - h, w, h, b);
            c.Rect(x, 250 - h, w, 2, b.Shade(0.2f));
            for (var wy = 250 - h + 12; wy < 170; wy += 22)
            {
                for (var wx = x + 10; wx < x + w - 16; wx += 24)
                {
                    c.Inset(wx, wy, 14, 14, rng.Chance(f == Sheets.SkyLit ? 0.4 : 0.1) ? Rgba.Hex("#ffd9a0") : b.Shade(-0.3f));
                }
            }
            // a shutter, and over it a sign
            c.Rect(x + 10, 196, w - 20, 54, Rgba.Hex("#2a2a34"));
            for (var sy = 198; sy < 250; sy += 3)
            {
                c.Rect(x + 10, sy, w - 20, 1, Rgba.Hex("#3e3e4a"));
            }
            var neon = Rgba.Hex(rng.Pick(["#ff4fa3", "#36e0ff", "#ffd166", "#7dff9a"]));
            var lit = f != Sheets.SkyDark || rng.Chance(0.3);
            c.Bevel(x + 14, 176, w - 28, 16, Rgba.Hex("#0d0b14"));
            if (lit)
            {
                c.Glow(x + w / 2f, 184, w / 2f, neon, 70);
                for (var gx = x + 20; gx < x + w - 24; gx += 8)
                {
                    c.Rect(gx, 180, 5, 8, neon);
                }
            }
            x += w;
        }
        // the pavement and the road, wet: neon smeared down in vertical reflections
        c.Rect(0, 250, SW, 14, Rgba.Hex("#2a2834"));
        c.Rect(0, 250, SW, 1, Rgba.Hex("#55526a"));
        c.Gradient(0, 264, SW, SH - 264, Rgba.Hex("#16141e"), Rgba.Hex("#0a0910"), 4);
        var refl = new Rng("street", "reflections");
        for (var i = 0; i < 40; i++)
        {
            var x = refl.Range(0, SW);
            var col = Rgba.Hex(refl.Pick(["#ff4fa3", "#36e0ff", "#ffd166", "#ffd9a0"]));
            var len = refl.Range(20, 80);
            for (var y = 0; y < len; y++)
            {
                if (Canvas.Dither(x, 270 + y, 0.8f - y / (float)len))
                {
                    c.Set(x, 270 + y, col.WithAlpha(f == Sheets.SkyDark ? (byte)50 : (byte)90));
                    c.Set(x + 1, 270 + y, col.WithAlpha(40));
                }
            }
        }
        for (var i = 0; i < 6; i++)
        {
            c.Ellipse(refl.Range(40, SW - 40), refl.Range(290, 350), refl.Range(30, 70), refl.Range(4, 8), Rgba.Hex("#5a7aa8").WithAlpha(40));
        }
        // a lamppost
        c.Rect(480, 110, 4, 154, Rgba.Hex("#0d0b14"));
        c.Rect(470, 106, 22, 5, Rgba.Hex("#0d0b14"));
        c.Glow(481, 116, 40, Rgba.Hex("#ffd9a0"), 80);
        c.Rect(474, 111, 14, 2, Rgba.Hex("#fff2c8"));
    }

    /// <summary>Aurum Tower, the family's: intact, hit, burning, fallen. Gold crown and emblem, setbacks, a spire.</summary>
    static void AurumTower(Canvas c, int f)
    {
        var body = Rgba.Hex("#2b2d42");
        var gold = Rgba.Hex("#e0b040");
        var rng = new Rng("aurum");
        var fallen = f == 3;
        var cut = fallen ? 150 : 0;
        // the shaft, in three setbacks
        foreach (var (x, y, w) in new[] { (28, 92, 104), (38, 52, 84), (48, 30, 64) })
        {
            var top = Math.Max(y, cut);
            c.Rect(x, top, w, Sheets.TowerH - top, body);
            c.Rect(x, top, 3, Sheets.TowerH - top, body.Shade(0.18f));
            c.Rect(x + w - 4, top, 4, Sheets.TowerH - top, body.Shade(-0.25f));
            if (!fallen)
            {
                c.Rect(x, y, w, 3, gold);
                c.Rect(x, y + 3, w, 1, gold.Shade(-0.4f));
            }
        }
        // windows: a grid with mullions, mostly lit warm (the family's floors at the top, all lit)
        for (var y = 36; y < Sheets.TowerH - 14; y += 6)
        {
            var (x0, x1) = y < 52 ? (52, 108) : y < 92 ? (42, 118) : (32, 128);
            for (var x = x0; x < x1; x += 5)
            {
                if (y < cut + 4)
                {
                    continue;
                }
                var lit = f switch
                {
                    0 => rng.Chance(y < 92 ? 0.95 : 0.65),
                    1 or 2 => rng.Chance(0.35),
                    _ => rng.Chance(0.05),
                };
                c.Rect(x, y, 3, 4, lit ? Rgba.Hex(y < 92 ? "#ffe8a0" : "#ffd166") : body.Shade(-0.3f));
                c.Set(x, y, lit ? Rgba.Hex("#fff8d8") : body.Shade(-0.15f));
            }
        }
        // the lobby
        c.Rect(36, Sheets.TowerH - 14, 88, 14, Rgba.Hex(f < 3 ? "#ffd9a0" : "#3a2a20"));
        for (var x = 40; x < 122; x += 8)
        {
            c.Rect(x, Sheets.TowerH - 14, 2, 14, body.Shade(-0.4f));
        }
        if (!fallen)
        {
            // the crown: a stepped gold pyramid, the emblem, the spire and its beacon
            for (var k = 0; k < 6; k++)
            {
                c.Rect(52 + k * 4, 26 - k * 4, 56 - k * 8, 4, gold.Shade(-0.05f * k));
                c.Rect(52 + k * 4, 26 - k * 4, 56 - k * 8, 1, gold.Shade(0.35f));
            }
            c.Rect(79, 0, 2, 6, gold.Shade(0.2f));
            c.Glow(80, 1, 6, Rgba.Hex("#ffd166"), 120);
            c.Ball(80, 42, 7, 7, gold);
            c.Line(77, 46, 80, 37, body);
            c.Line(83, 46, 80, 37, body);
            c.Rect(78, 43, 5, 1, body);
        }
        if (f is 1 or 2)
        {
            // the hit: a hole blown in the upper floors, burning at the edges
            c.Ball(96, 120, 18, 13, Rgba.Hex("#1a0e0a"), false);
            c.Ellipse(96, 120, 12, 8, Rgba.Hex("#0a0505"));
            c.Glow(96, 120, 34, Rgba.Hex("#ff6a1f"), 110);
            foreach (var (x, y) in new[] { (84, 112), (108, 116), (90, 130), (104, 128) })
            {
                c.Ball(x, y, 4, 5, Rgba.Hex("#ff8a30"), false);
                c.Ellipse(x, y + 1, 2, 2.5f, Rgba.Hex("#ffe0a0"));
            }
        }
        if (f == 2)
        {
            // the fire spreads: floors alight, smoke pouring up past the crown
            foreach (var (x, y, r) in new[] { (50, 180, 10f), (70, 150, 12f), (118, 200, 9f), (60, 230, 8f), (110, 90, 9f) })
            {
                c.Glow(x, y, r * 2.5f, Rgba.Hex("#ff6a1f"), 90);
                c.Ball(x, y, r, r * 0.7f, Rgba.Hex("#ff6a1f"), false);
                c.Ball(x, y + 2, r * 0.5f, r * 0.35f, Rgba.Hex("#ffd166"), false);
            }
            for (var k = 0; k < 10; k++)
            {
                c.Ball(96 - k * 6 + rng.Range(-4, 4), 100 - k * 11, 10 + k * 1.5f, 8 + k, Rgba.Hex("#3a3638").WithAlpha((byte)(210 - k * 12)), false);
            }
        }
        if (fallen)
        {
            // the break: a jagged top, burning, smoke
            for (var x = 28; x < 132; x++)
            {
                var jag = (int)(MathF.Abs(MathF.Sin(x * 0.7f)) * 8 + MathF.Abs(MathF.Sin(x * 0.23f)) * 10);
                c.Erase(x, cut, 1, jag);
                c.Set(x, cut + jag, Rgba.Hex("#ff6a1f"));
            }
            c.Glow(80, cut + 8, 50, Rgba.Hex("#ff6a1f"), 100);
            for (var k = 0; k < 12; k++)
            {
                c.Ball(80 + rng.Range(-40, 40), cut - k * 12, 14 + k * 2, 10 + k, Rgba.Hex("#3a3638").WithAlpha((byte)(220 - k * 14)), false);
            }
        }
    }

    /// <summary>The attacker's tower: a black wedge with red trim. Lit; gone dark; every panel a screen; top floor blown.</summary>
    static void VantaTower(Canvas c, int f)
    {
        var body = Rgba.Hex("#1a1a26");
        var red = Rgba.Hex("#ff3355");
        var rng = new Rng("vanta");
        // a wedge: the roof slopes up to the right
        for (var x = 30; x < 130; x++)
        {
            var top = 70 - (x - 30) * 50 / 100;
            c.Rect(x, top, 1, Sheets.TowerH - top, body.Shade(x < 34 ? 0.2f : x > 125 ? -0.3f : 0));
            c.Set(x, top, f == Sheets.SkyDark ? red.Shade(-0.6f) : red);
        }
        // red light strips up the corners
        foreach (var x in new[] { 31, 128 })
        {
            c.Rect(x, 40, 1, Sheets.TowerH - 40, f == 1 ? red.Shade(-0.7f) : red.WithAlpha(200));
        }
        // windows: cool white bands
        for (var y = 74; y < Sheets.TowerH - 12; y += 5)
        {
            for (var x = 36; x < 124; x += 4)
            {
                var top = 70 - (x - 30) * 50 / 100;
                if (y < top + 6)
                {
                    continue;
                }
                var lit = f switch
                {
                    1 => rng.Chance(0.04),
                    3 => rng.Chance(0.3),
                    _ => rng.Chance(0.55),
                };
                c.Rect(x, y, 3, 3, lit ? Rgba.Hex("#d8e8ff").WithAlpha(220) : body.Shade(0.08f));
            }
        }
        // the logo: a red V high on the face
        var logo = f == 1 ? red.Shade(-0.7f) : red;
        if (f != 1)
        {
            c.Glow(80, 82, 18, red, 80);
        }
        c.Line(70, 74, 80, 94, logo);
        c.Line(71, 74, 81, 94, logo);
        c.Line(90, 74, 80, 94, logo);
        c.Line(89, 74, 79, 94, logo);
        // the lobby
        c.Rect(36, Sheets.TowerH - 12, 88, 12, f == 1 ? Rgba.Hex("#16141e") : Rgba.Hex("#c8d8f0"));
        if (f == Sheets.VantaBroadcast)
        {
            // every panel a screen: the footage of Aurum burning, with scan lines
            c.Glow(80, 190, 70, Rgba.Hex("#ff8a30"), 70);
            c.Rect(40, 130, 80, 120, Rgba.Hex("#1a0a08"));
            c.Gradient(40, 130, 80, 120, Rgba.Hex("#3a1410"), Rgba.Hex("#ff6a1f"), 5);
            c.Rect(70, 150, 22, 100, Rgba.Hex("#140a0a"));
            c.Rect(74, 142, 14, 8, Rgba.Hex("#140a0a"));
            c.Ball(84, 175, 12, 9, Rgba.Hex("#ffd166"), false);
            for (var y = 130; y < 250; y += 2)
            {
                c.Rect(40, y, 80, 1, Rgba.Hex("#000000").WithAlpha(60));
            }
            c.Rect(40, 236, 80, 14, Rgba.Hex("#b3263c"));
            for (var x = 44; x < 116; x += 5)
            {
                c.Rect(x, 240, 3, 5, Rgba.Hex("#ffffff"));
            }
        }
        if (f == Sheets.VantaBlown)
        {
            // the executive floor: windows out, smoke, police lights below
            c.Ball(100, 48, 16, 9, Rgba.Hex("#0a0508"), false);
            for (var k = 0; k < 8; k++)
            {
                c.Line(100, 48, 100 + rng.Range(-20, 20), 48 + rng.Range(-12, 12), Rgba.Hex("#e8f4ff").WithAlpha(120));
            }
            for (var k = 0; k < 8; k++)
            {
                c.Ball(104 + k * 5, 36 - k * 4, 6 + k, 4 + k, Rgba.Hex("#3a3638").WithAlpha((byte)(190 - k * 18)), false);
            }
            c.Glow(50, Sheets.TowerH - 6, 30, Rgba.Hex("#ff3355"), 110);
            c.Glow(110, Sheets.TowerH - 6, 30, Rgba.Hex("#3a6aff"), 110);
        }
    }

    /// <summary>The air car: flying (two thruster frames), hit and burning, wrecked.</summary>
    static void Aircar(Canvas c, int f)
    {
        var hit = f >= 2;
        var hull = Rgba.Hex(f == 3 ? "#3a3d46" : "#e8e6e3");
        // the hull: a long low teardrop, nose right
        for (var x = 6; x < 60; x++)
        {
            var k = (x - 6) / 54f;
            var half = (int)(7 * MathF.Sin(MathF.Min(1, k * 1.4f) * MathF.PI * 0.5f) * (k > 0.85f ? (1 - k) / 0.15f * 0.6f + 0.4f : 1));
            c.Rect(x, 18 - half, 1, half * 2, hull);
        }
        c.Gradient(6, 18, 54, 7, hull.Shade(-0.1f), hull.Shade(-0.45f), 3);
        c.Rect(8, 17, 50, 1, Rgba.Hex("#e0b040"));
        // the canopy, with two shapes inside: the heir and a drone's glowing eye
        var glass = Rgba.Hex(hit ? "#2a4a58" : "#36c8f0");
        for (var x = 26; x < 48; x++)
        {
            var h = (int)(6 * MathF.Sin((x - 26) / 22f * MathF.PI));
            c.Gradient(x, 12 - h, 1, h + 1, glass.Shade(0.3f), glass.Shade(-0.3f), 2);
        }
        c.Ball(34, 10, 2.5f, 2.5f, Rgba.Hex("#14121a"), false);
        c.Rect(32, 12, 5, 2, Rgba.Hex("#14121a"));
        c.Ball(41, 11, 2, 1.6f, Rgba.Hex("#2a2d3a"), false);
        c.Set(41, 11, Rgba.Hex("#5ae6ff"));
        c.Line(29, 8, 33, 6, Rgba.Hex("#ffffff").WithAlpha(160));
        // lights
        c.Rect(57, 16, 3, 2, Rgba.Hex(f == 3 ? "#3a3a3a" : "#fff2c8"));
        c.Rect(6, 16, 2, 3, Rgba.Hex(f == 3 ? "#3a1a1a" : "#ff3355"));
        // thruster pods
        foreach (var x in new[] { 10, 44 })
        {
            c.Bevel(x, 23, 12, 4, Rgba.Hex("#2a2d3a"));
            if (f < 2)
            {
                c.Ellipse(x + 6, 28, 4, 1.5f + f, Rgba.Hex("#5ae6ff").WithAlpha(180));
                c.Ellipse(x + 6, 28, 2, 0.8f + f * 0.5f, Rgba.Hex("#e8fbff"));
            }
        }
        if (hit)
        {
            // scorched, cracked, burning at the tail
            c.Ball(18, 17, 7, 5, Rgba.Hex("#1a1416").WithAlpha(200), false);
            c.Line(30, 7, 40, 13, Rgba.Hex("#e8f4ff"));
            c.Line(36, 6, 33, 12, Rgba.Hex("#e8f4ff"));
            if (f == 2)
            {
                c.Glow(14, 14, 10, Rgba.Hex("#ff6a1f"), 120);
                c.Ball(14, 13, 5, 5, Rgba.Hex("#ff6a1f"), false);
                c.Ball(14, 14, 2.5f, 2.5f, Rgba.Hex("#fff2a8"), false);
            }
        }
        c.Rim(0, 0, Sheets.AircarW, Sheets.AircarH, 0.1f, -0.15f);
        c.SelOutline(0, 0, Sheets.AircarW, Sheets.AircarH, Rgba.Outline, 0.75f);
    }

    /// <summary>
    /// An unmarked gunship, nose left (they come in from the right): an armoured teardrop with a red slit of a
    /// cockpit, a chin gun, a tail boom and fin, and a tilting engine pod on a stub wing, thrusting down.
    /// </summary>
    static void Gunship(Canvas c, int f)
    {
        var body = Rgba.Hex("#24262e");
        // the fuselage: deep at the front, tapering into the boom
        for (var x = 6; x < 60; x++)
        {
            var k = (x - 6) / 54f;
            var half = (int)(9 * MathF.Sqrt(MathF.Max(0, MathF.Sin(MathF.Min(1, k * 1.6f) * MathF.PI * 0.5f))) * (k > 0.6f ? 1 - (k - 0.6f) * 1.6f : 1));
            c.Rect(x, 20 - half, 1, half * 2, body);
        }
        c.Rect(56, 16, 32, 4, body);
        c.Rect(56, 16, 32, 1, body.Shade(0.25f));
        // the tail fin and its blinking light
        for (var y = 0; y < 12; y++)
        {
            c.Rect(80 + y / 3, 4 + y, 8 - y / 3, 1, body.Shade(-0.05f));
        }
        c.Set(86, 4, Rgba.Hex(f == 0 ? "#ff3355" : "#4a1018"));
        if (f == 0)
        {
            c.Glow(86, 4, 4, Rgba.Hex("#ff3355"), 120);
        }
        // the cockpit slit and the chin gun
        c.Rect(10, 16, 14, 2, Rgba.Hex("#8a1020"));
        c.Rect(10, 16, 14, 1, Rgba.Hex("#ff3355"));
        c.Bevel(12, 27, 6, 4, Rgba.Hex("#3e4452"));
        c.Rect(4, 28, 9, 2, Rgba.Hex("#2a2d3a"));
        c.Bevel(20, 24, 4, 3, Rgba.Hex("#c9d2e0"));
        // stub wing, a pod of missiles, the engine nacelle and its thrust
        c.Bevel(30, 21, 26, 3, body.Shade(0.08f));
        c.Bevel(34, 24, 14, 4, Rgba.Hex("#3e4452"));
        foreach (var x in new[] { 35, 39, 43 })
        {
            c.Set(x, 26, Rgba.Hex("#ff3355"));
        }
        c.Bevel(44, 14, 10, 18, body.Shade(0.12f));
        c.Rect(44, 31, 10, 2, Rgba.Hex("#0d0f12"));
        var thrust = 6 + f * 3;
        c.Glow(49, 34 + thrust / 2f, 7 + f, Rgba.Hex("#5ae6ff"), 120);
        c.Rect(46, 33, 6, thrust, Rgba.Hex("#5ae6ff").WithAlpha(150));
        c.Rect(48, 33, 2, thrust - 2, Rgba.Hex("#e8fbff"));
        // the rotor blur above
        c.Rect(28 - f * 3, 5, 44 + f * 6, 1, Rgba.Hex("#8a909e").WithAlpha(110));
        c.Rect(48, 6, 2, 8, body.Shade(-0.1f));
        c.Rim(0, 0, Sheets.GunshipW, Sheets.GunshipH, 0.12f, -0.2f);
        c.SelOutline(0, 0, Sheets.GunshipW, Sheets.GunshipH, Rgba.Outline, 0.8f);
    }

    static void Missile(Canvas c, int f)
    {
        c.Rect(5, 3, 9, 2, Rgba.Hex("#c9d2e0"));
        c.Rect(5, 3, 9, 1, Rgba.Hex("#ffffff"));
        c.Rect(13, 3, 2, 2, Rgba.Hex("#ff3355"));
        c.Rect(5, 2, 2, 1, Rgba.Hex("#8a909e"));
        c.Rect(5, 5, 2, 1, Rgba.Hex("#8a909e"));
        c.Rect(f == 0 ? 1 : 2, 3, f == 0 ? 4 : 3, 2, Rgba.Hex("#ffb020"));
        c.Set(4, 3, Rgba.Hex("#fff2a8"));
    }
}
