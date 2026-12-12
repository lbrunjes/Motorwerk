namespace Inheritance.Baker;

/// <summary>Where a character's parts sit in one 32×32 frame, for a direction and pose. Every layer draws over the same parts.</summary>
readonly record struct Parts(R Head, R Torso, R ArmL, R ArmR, R LegL, R LegR, (int X, int Y) Hand, int Dir, bool Lying);

readonly record struct R(int X, int Y, int W, int H);

/// <summary>Draws every sprite sheet the game uses. Each sheet's layout comes from <see cref="Sheets"/>.</summary>
static partial class Art
{
    const int C = Sheets.Cell;

    public static void BakeAll(string assets)
    {
        var dir = Path.Combine(assets, "sheets");
        Console.WriteLine("Drawing sprite sheets:");
        Layer(Path.Combine(dir, "body.png"), Sheets.SkinTones, DrawBody);
        Layer(Path.Combine(dir, "legs.png"), Sheets.ClothColors, DrawLegs);
        Layer(Path.Combine(dir, "torso.png"), Sheets.TorsoStyles * Sheets.ClothColors, DrawTorso);
        Layer(Path.Combine(dir, "hair.png"), Sheets.HairStyles * Sheets.HairColors, DrawHair);
        Layer(Path.Combine(dir, "cyber.png"), Sheets.CyberStyles, DrawCyber);
        Layer(Path.Combine(dir, "gear.png"), Sheets.GearKinds, DrawGear);
        Layer(Path.Combine(dir, "drones.png"), Sheets.DroneModels.Length * Sheets.DroneMarks, DrawDrone);
        Tiles(Path.Combine(dir, "tiles.png"));
        Props(Path.Combine(dir, "props.png"));
        Decals(Path.Combine(dir, "decals.png"));
        Greebles(Path.Combine(dir, Sheets.GreebleSheet));
        Fx(Path.Combine(dir, "fx.png"));
        Items(Path.Combine(dir, "items.png"), Path.Combine(dir, "items.json"));
        Cutscene(dir);
        Icon(Path.Combine(assets, "icon.png"));
    }

    /// <summary>A layered character sheet: one row per variant, Directions × Poses frames per row.</summary>
    static void Layer(string path, int variants, Action<Canvas, int, int, Parts> draw)
    {
        var canvas = new Canvas(Sheets.FramesPerVariant * C, variants * C);
        for (var v = 0; v < variants; v++)
        {
            for (var d = 0; d < Sheets.Directions; d++)
            {
                for (var p = 0; p < Sheets.Poses; p++)
                {
                    var ox = (d * Sheets.Poses + p) * C;
                    var oy = v * C;
                    var cell = new Canvas(C, C);
                    draw(cell, v, d, Pose(d, p));
                    canvas.Blit(cell, ox, oy);
                }
            }
        }
        canvas.Save(path);
    }

    /// <summary>The body geometry. Directions: 0 down (facing the camera), 1 left, 2 right, 3 up (away).</summary>
    static Parts Pose(int dir, int pose)
    {
        if (pose == Sheets.PoseDown)
        {
            return new(new(3, 20, 8, 8), new(11, 20, 10, 9), new(12, 18, 8, 2), new(12, 29, 8, 2), new(21, 21, 8, 3), new(21, 25, 8, 3), (20, 30), dir, true);
        }
        var step = pose switch
        {
            Sheets.PoseWalkA => 1,
            Sheets.PoseWalkB => -1,
            _ => 0,
        };
        var side = dir is 1 or 2;
        var flip = dir == 2 ? -1 : 1;
        // in profile the head leans a pixel toward the way the character faces
        var head = new R(dir switch { 1 => 11, 2 => 13, _ => 12 }, 4, 8, 8);
        var torso = side ? new R(12, 12, 8, 10) : new R(11, 12, 10, 10);
        R armL, armR, legL, legR;
        if (side)
        {
            armL = new R(15 + step * 2 * flip, 13, 3, 9);
            armR = new R(14 - step * 2 * flip, 13, 3, 9);
            legL = new R(13 + step * 2, 22, 3, 7);
            legR = new R(16 - step * 2, 22, 3, 7);
        }
        else
        {
            armL = new R(8, 12 + step, 3, 9);
            armR = new R(21, 12 - step, 3, 9);
            legL = new R(12, 22 - Math.Max(0, step), 4, 7);
            legR = new R(16, 22 - Math.Max(0, -step), 4, 7);
        }
        (int, int) hand = dir switch
        {
            0 => (22, 21 - step),
            1 => (14, 21),
            2 => (17, 21),
            _ => (22, 20 + step),
        };
        if (pose == Sheets.PoseAttack)
        {
            (armR, hand) = dir switch
            {
                0 => (new R(19, 15, 3, 10), (20, 26)),
                1 => (new R(5, 15, 10, 3), (5, 16)),
                2 => (new R(17, 15, 10, 3), (26, 16)),
                _ => (new R(19, 7, 3, 9), (20, 6)),
            };
        }
        return new(head, torso, armL, armR, legL, legR, hand, dir, false);
    }

    static void Fill(Canvas c, R r, Rgba color) => c.Rect(r.X, r.Y, r.W, r.H, color);

    static void DrawBody(Canvas c, int skin, int dir, Parts p)
    {
        var tone = Rgba.Hex(Sheets.SkinHex[skin]);
        var shoe = Rgba.Hex("#1b1b22");
        if (p.Lying)
        {
            Fill(c, p.Head, tone);
            Fill(c, p.Torso, tone);
            Fill(c, p.LegL, tone);
            Fill(c, p.LegR, tone);
            c.Rect(29, 21, 2, 3, shoe);
            c.Rect(29, 25, 2, 3, shoe);
            c.Rect(5, 23, 1, 1, Rgba.Outline);
            c.Rect(5, 25, 1, 1, Rgba.Outline);
            c.Rim(0, 0, C, C, 0.12f, -0.18f);
            c.SelOutline(0, 0, C, C, Rgba.Outline, 0.75f);
            return;
        }
        // a soft contact shadow under the feet
        c.Ellipse(16, 30.5f, 7, 1.8f, Rgba.Outline.WithAlpha(70));
        // back arm first so the torso covers it
        var (back, front) = dir == 2 ? (p.ArmR, p.ArmL) : (p.ArmL, p.ArmR);
        Fill(c, back, tone.Shade(-0.2f));
        Fill(c, p.LegL, tone);
        Fill(c, p.LegR, tone);
        Fill(c, p.Torso, tone);
        Fill(c, p.Head, tone);
        c.Rect(p.Head.X, p.Head.Y + p.Head.H - 1, p.Head.W, 1, tone.Shade(-0.15f));
        // the shaded side of the face: the right from the front and back (light comes from the upper left), the back of the head in profile
        var hd = p.Head;
        c.Rect(dir == 2 ? hd.X : hd.X + hd.W - 2, hd.Y + 1, 2, hd.H - 2, tone.Shade(-0.12f));
        foreach (var (x, y) in new[] { (hd.X, hd.Y), (hd.X + hd.W - 1, hd.Y), (hd.X, hd.Y + hd.H - 1), (hd.X + hd.W - 1, hd.Y + hd.H - 1) })
        {
            c.Erase(x, y, 1, 1);
        }
        Fill(c, front, tone);
        c.Rect(front.X, front.Y + front.H - 2, front.W, 2, tone.Shade(0.08f));
        // boots, with a lit toe cap
        foreach (var leg in new[] { p.LegL, p.LegR })
        {
            c.Rect(leg.X, leg.Y + leg.H, leg.W, 2, shoe);
            c.Set(leg.X, leg.Y + leg.H, shoe.Shade(0.35f));
        }
        // faces: eyes looking the right way
        var eye = Rgba.Hex("#14121a");
        switch (dir)
        {
            case 0:
                c.Rect(14, 7, 1, 2, eye);
                c.Rect(17, 7, 1, 2, eye);
                c.Set(14, 6, tone.Shade(-0.3f));
                c.Set(17, 6, tone.Shade(-0.3f));
                c.Rect(15, 10, 2, 1, tone.Shade(-0.3f));
                c.Set(13, 9, Rgba.Mix(tone.Shade(0.1f), Rgba.Hex("#ff8080"), 0.2f));
                break;
            case 1 or 2:
                // a profile: one eye near the front, a nose past the head's edge, a mouth under it
                var edge = dir == 1 ? hd.X : hd.X + hd.W - 1;
                var inward = dir == 1 ? 1 : -1;
                c.Rect(edge + inward, 7, 1, 2, eye);
                c.Set(edge + inward, 6, tone.Shade(-0.3f));
                c.Set(edge - inward, 8, tone);
                c.Set(edge - inward, 9, tone.Shade(-0.15f));
                c.Set(edge, 10, tone.Shade(-0.3f));
                break;
        }
        c.Rim(0, 0, C, C, 0.12f, -0.18f);
        c.SelOutline(0, 0, C, C, Rgba.Outline, 0.75f);
    }

    static void DrawLegs(Canvas c, int color, int dir, Parts p)
    {
        var cloth = Rgba.Hex(Sheets.ClothHex[color]).Shade(-0.2f);
        Fill(c, p.LegL, cloth);
        Fill(c, p.LegR, cloth.Shade(p.Lying ? -0.1f : -0.08f));
        if (!p.Lying)
        {
            // the inside of each leg in shade, a knee crease, and a belt with a buckle
            c.Rect(p.LegL.X + p.LegL.W - 1, p.LegL.Y, 1, p.LegL.H, cloth.Shade(-0.25f));
            c.Rect(p.LegR.X, p.LegR.Y, 1, p.LegR.H, cloth.Shade(-0.3f));
            c.Rect(p.LegL.X, p.LegL.Y + 4, p.LegL.W - 1, 1, cloth.Shade(-0.15f));
            c.Rect(p.Torso.X, 21, p.Torso.W, 2, Rgba.Hex("#1b1b22"));
            if (dir == 0)
            {
                c.Rect(15, 21, 2, 2, Rgba.Hex("#9aa4b0"));
            }
        }
        c.Rim(0, 0, C, C, 0.1f, -0.15f);
    }

    static void DrawTorso(Canvas c, int variant, int dir, Parts p)
    {
        var style = variant / Sheets.ClothColors;
        var cloth = Rgba.Hex(Sheets.ClothHex[variant % Sheets.ClothColors]);
        if (style == 3)
        {
            cloth = cloth.Shade(-0.25f);
        }
        var t = p.Torso;
        Fill(c, t, cloth);
        if (p.Lying)
        {
            c.Rect(t.X, t.Y, t.W, 2, cloth.Shade(0.15f));
            return;
        }
        // sleeves over the upper arms (full sleeves for armour and hoodies)
        var sleeve = style is 2 or 3 ? 9 : 5;
        foreach (var arm in new[] { p.ArmL, p.ArmR })
        {
            var horizontal = arm.W > arm.H;
            c.Rect(arm.X, arm.Y, horizontal ? Math.Min(arm.W, sleeve) : arm.W, horizontal ? arm.H : Math.Min(arm.H, sleeve), cloth.Shade(arm == p.ArmL && dir == 2 ? -0.15f : 0));
        }
        c.Rect(t.X, t.Y, t.W, 1, cloth.Shade(0.2f));
        // the side away from the light, and a fold under the chest
        if (dir is 0 or 3)
        {
            c.Rect(t.X + t.W - 3, t.Y + 1, 3, t.H - 1, cloth.Shade(-0.12f));
            c.Rect(t.X + 2, t.Y + 6, t.W - 5, 1, cloth.Shade(-0.08f));
        }
        else
        {
            c.Rect(dir == 1 ? t.X + t.W - 2 : t.X, t.Y + 1, 2, t.H - 1, cloth.Shade(-0.15f));
        }
        switch (style)
        {
            case 0: // suit: shirt and tie
                if (dir == 0)
                {
                    c.Rect(15, 12, 2, 4, Rgba.Hex("#e8e6e3"));
                    c.Rect(15, 13, 2, 5, Rgba.Hex("#b3263c"));
                    c.Line(13, 12, 15, 16, cloth.Shade(-0.3f));
                    c.Line(18, 12, 16, 16, cloth.Shade(-0.3f));
                }
                break;
            case 1: // jacket: collar and zip
                c.Rect(t.X, t.Y, t.W, 2, cloth.Shade(0.25f));
                if (dir == 0)
                {
                    c.Rect(16, 13, 1, 8, cloth.Shade(-0.35f));
                }
                break;
            case 2: // hoodie: hood behind the head and a pocket
                if (dir != 3)
                {
                    c.Rect(13, 11, 6, 2, cloth.Shade(-0.2f));
                }
                else
                {
                    c.Rect(12, 6, 8, 7, cloth.Shade(-0.1f));
                }
                if (dir == 0)
                {
                    c.Rect(13, 18, 6, 3, cloth.Shade(-0.15f));
                }
                break;
            default: // armour: chest plate and straps
                c.Rect(t.X + 1, t.Y + 2, t.W - 2, 5, cloth.Shade(0.3f));
                c.Rect(t.X + 2, t.Y + 7, t.W - 4, 1, Rgba.Hex("#e0a81c"));
                c.Rect(t.X, t.Y, 2, 3, cloth.Shade(0.4f));
                c.Rect(t.X + t.W - 2, t.Y, 2, 3, cloth.Shade(0.4f));
                break;
        }
        c.Rim(0, 0, C, C, 0.12f, -0.2f);
    }

    static void DrawHair(Canvas c, int variant, int dir, Parts p)
    {
        var style = variant / Sheets.HairColors;
        var hair = Rgba.Hex(Sheets.HairHex[variant % Sheets.HairColors]);
        var h = p.Head;
        if (p.Lying)
        {
            c.Rect(h.X, h.Y, 3, h.H, hair);
            return;
        }
        var back = dir == 3;
        // in profile the hair covers the back of the head, the side away from the face
        var side = dir is 1 or 2;
        var nape = dir == 1 ? h.X + h.W - 3 : h.X;
        switch (style)
        {
            case 0: // shaved
                c.Rect(h.X, h.Y, h.W, back ? 4 : 2, hair.WithAlpha(150));
                if (side)
                {
                    c.Rect(nape, h.Y, 3, 4, hair.WithAlpha(150));
                }
                break;
            case 1: // short
                c.Rect(h.X, h.Y - 1, h.W, back ? 7 : 3, hair);
                if (side)
                {
                    c.Rect(nape, h.Y, 3, 6, hair);
                }
                else
                {
                    c.Rect(h.X, h.Y, 1, 4, hair);
                    c.Rect(h.X + h.W - 1, h.Y, 1, 4, hair);
                }
                break;
            case 2: // long
                c.Rect(h.X - 1, h.Y - 1, h.W + 2, back ? 12 : 3, hair);
                if (side)
                {
                    c.Rect(dir == 1 ? h.X + h.W - 4 : h.X - 1, h.Y, 5, 11, hair);
                }
                else if (!back)
                {
                    c.Rect(h.X - 1, h.Y, 2, 11, hair);
                    c.Rect(h.X + h.W - 1, h.Y, 2, 11, hair);
                }
                break;
            case 3: // mohawk
                c.Rect(h.X + 3, h.Y - 3, 2, back ? 10 : 6, hair);
                c.Rect(h.X, h.Y, h.W, 1, hair.Shade(-0.4f).WithAlpha(160));
                break;
            default: // bun
                c.Rect(h.X, h.Y - 1, h.W, back ? 6 : 3, hair);
                if (side)
                {
                    c.Rect(nape, h.Y, 3, 5, hair);
                }
                c.Ellipse(dir switch { 1 => h.X + h.W, 2 => h.X - 1, _ => h.X + 4 }, side ? h.Y + 1 : h.Y - 2, 2.5f, 2.5f, hair);
                break;
        }
        // a shine across the crown, and the corners rounded off
        if (style is 1 or 2 or 4)
        {
            var shineY = back ? h.Y + 1 : h.Y;
            c.Rect(h.X + 1, shineY, 3, 1, hair.Shade(0.35f));
            c.Set(h.X + 4, shineY, hair.Shade(0.2f));
            c.Erase(h.X - (style == 2 ? 1 : 0), h.Y - 1, 1, 1);
            c.Erase(h.X + h.W - (style == 2 ? 0 : 1), h.Y - 1, 1, 1);
        }
        if (style == 3)
        {
            c.Rect(h.X + 3, h.Y - 3, 1, back ? 10 : 6, hair.Shade(0.3f));
        }
        c.Rim(0, 0, C, C, 0.1f, -0.2f);
        c.SelOutline(0, 0, C, C, Rgba.Outline.WithAlpha(200), 0.7f);
    }

    static void DrawCyber(Canvas c, int style, int dir, Parts p)
    {
        var glow = Rgba.Hex("#ff3355");
        var chrome = Rgba.Hex("#c9d2e0");
        if (p.Lying)
        {
            if (style == 1)
            {
                Fill(c, p.ArmL, chrome);
            }
            return;
        }
        switch (style)
        {
            case 0: // cybereyes
                if (dir == 0)
                {
                    c.Set(14, 8, glow);
                    c.Set(17, 8, glow);
                    c.Set(14, 7, glow.WithAlpha(90));
                    c.Set(17, 7, glow.WithAlpha(90));
                }
                else if (dir != 3)
                {
                    c.Set(dir == 1 ? p.Head.X + 1 : p.Head.X + p.Head.W - 2, 7, glow);
                }
                break;
            case 1: // cyberarm
                Fill(c, p.ArmR, chrome);
                c.Rect(p.ArmR.X, p.ArmR.Y + 3, p.ArmR.W, 1, chrome.Shade(-0.4f));
                c.Set(p.ArmR.X + 1, p.ArmR.Y + 1, Rgba.Hex("#ffffff"));
                break;
            default: // face plate
                if (dir != 3)
                {
                    var x = dir switch { 1 => p.Head.X, 2 => p.Head.X + p.Head.W - 4, _ => 12 };
                    c.Rect(x, 6, 4, 5, chrome.Shade(-0.1f));
                    c.Set(x + 1, 8, Rgba.Hex("#5ae6ff"));
                }
                break;
        }
    }

    static void DrawGear(Canvas c, int kind, int dir, Parts p)
    {
        var (x, y) = p.Hand;
        var metal = Rgba.Hex("#3e4452");
        var horizontal = dir is 1 or 2;
        var sign = dir == 1 ? -1 : 1;
        void Bar(int length, int thick, Rgba color)
        {
            if (horizontal)
            {
                c.Rect(sign > 0 ? x : x - length + 1, y - thick / 2, length, thick, color);
            }
            else
            {
                c.Rect(x - thick / 2, dir == 3 ? y - length + 1 : y, thick, length, color);
            }
        }
        // the far end of the bar: where a muzzle or a tip is
        var (tx, ty) = horizontal ? (x + sign * 10, y) : (x, dir == 3 ? y - 10 : y + 10);
        switch (kind)
        {
            case 0:
                Bar(5, 2, metal);
                Bar(2, 3, metal.Shade(-0.3f));
                break;
            case 1:
                Bar(8, 3, metal.Shade(-0.2f));
                Bar(3, 4, metal.Shade(-0.4f));
                Bar(8, 1, metal.Shade(0.2f));
                break;
            case 2:
                Bar(12, 2, metal.Shade(-0.3f));
                Bar(5, 3, Rgba.Hex("#2a2d3a"));
                Bar(12, 1, metal.Shade(0.1f));
                break;
            case 3:
                c.Glow(tx, ty, 4, Rgba.Hex("#9fe8ff"), 45);
                Bar(10, 1, Rgba.Hex("#e8f4ff"));
                Bar(3, 3, Rgba.Hex("#3a2020"));
                break;
            default:
                Bar(9, 2, Rgba.Hex("#f2b705"));
                Bar(3, 2, Rgba.Hex("#2a2d3a"));
                c.Glow(horizontal ? x + sign * 8 : x, dir == 3 ? y - 8 : y + 8, 3, Rgba.Hex("#5ae6ff"), 80);
                break;
        }
        c.SelOutline(0, 0, C, C, Rgba.Outline.WithAlpha(200), 0.8f);
    }

    static void DrawDrone(Canvas c, int variant, int dir, Parts p)
    {
        var model = variant / Sheets.DroneMarks;
        var mark = variant % Sheets.DroneMarks;
        var shell = Rgba.Hex(mark switch
        {
            0 => "#c9a227",
            1 => "#9aa4b0",
            _ => "#2a2d3a",
        });
        var accent = Rgba.Hex(mark == 2 ? "#ff3355" : "#5ae6ff");
        var bob = p.Lying ? 0 : (p.Hand.Y % 2 == 0 ? 1 : 0);
        var down = p.Lying;
        switch (model)
        {
            case 0: // hover: a disc with two rotors
                var cy = down ? 26 : 14 + bob;
                c.Ellipse(16, down ? cy + 3 : 29, down ? 8 : 6, 1.8f, Rgba.Outline.WithAlpha(80));
                c.Rect(9, cy - 3, 2, 3, shell.Shade(-0.4f));
                c.Rect(21, cy - 3, 2, 3, shell.Shade(-0.4f));
                c.Ball(16, cy, 7, 5, shell);
                c.Rect(9, cy + 1, 14, 1, shell.Shade(-0.35f));
                if (!down)
                {
                    // spinning rotors: a translucent blur with a lit blade
                    c.Ellipse(10, cy - 3, 4, 1, Rgba.Hex("#dddddd").WithAlpha(90));
                    c.Ellipse(22, cy - 3, 4, 1, Rgba.Hex("#dddddd").WithAlpha(90));
                    c.Rect(bob == 1 ? 7 : 9, cy - 3, 3, 1, Rgba.Hex("#f0f0f0"));
                    c.Rect(bob == 1 ? 21 : 23, cy - 3, 3, 1, Rgba.Hex("#f0f0f0"));
                    var ex = dir == 1 ? 11 : dir == 2 ? 19 : 15;
                    if (dir != 3)
                    {
                        c.Glow(ex + 1, cy + 1, 3, accent, 90);
                        c.Rect(ex, cy, 2, 2, accent);
                        c.Set(ex, cy, accent.Shade(0.6f));
                    }
                }
                break;
            case 1: // crawler: a tracked box
                var by = down ? 20 : 14;
                c.Ellipse(16, by + 14, 10, 1.8f, Rgba.Outline.WithAlpha(80));
                // tracks with treads that move between frames
                c.Bevel(6, by + 8, 20, 5, Rgba.Hex("#1b1b22"), 0.3f, -0.3f);
                for (var x = 7 + (p.Hand.Y + bob) % 3; x < 25; x += 3)
                {
                    c.Rect(x, by + 9, 1, 3, Rgba.Hex("#3e4452"));
                }
                c.Bevel(8, by, 16, 9, shell);
                c.Rect(8, by + 2, 16, 1, shell.Shade(-0.25f));
                c.Bevel(12, by - 4, 8, 5, shell.Shade(-0.2f));
                c.Rect(19, by - 2, 7, 2, Rgba.Hex("#3e4452"));
                if (!down)
                {
                    var ex = dir == 1 ? 9 : dir == 2 ? 21 : 15;
                    if (dir != 3)
                    {
                        c.Glow(ex + 1, by + 5, 3, accent, 90);
                    }
                    c.Rect(ex, by + 4, 2, 2, accent);
                }
                break;
            default: // quad: a body on four legs
                var qy = down ? 22 : 14 + bob;
                c.Ellipse(16, 29, 10, 1.8f, Rgba.Outline.WithAlpha(80));
                foreach (var (lx, phase) in new[] { (7, 0), (11, 1), (19, 0), (23, 1) })
                {
                    var lift = !down && (phase == 0) == (bob == 1) ? 1 : 0;
                    var len = down ? 3 : 8 - lift;
                    c.Rect(lx, qy + 4, 2, len, shell.Shade(-0.35f));
                    c.Rect(lx, qy + 4, 1, len, shell.Shade(-0.15f));
                    c.Rect(lx - (lx < 16 ? 1 : 0), qy + 3 + len, 3, 1, Rgba.Hex("#1b1b22"));
                }
                c.Ball(16, qy + 2, 9, 4, shell);
                c.Rect(10, qy + 3, 12, 1, shell.Shade(-0.3f));
                if (!down)
                {
                    var ex = dir == 1 ? 8 : dir == 2 ? 22 : 15;
                    if (dir != 3)
                    {
                        c.Glow(ex + 1, qy + 2, 3, accent, 90);
                    }
                    c.Rect(ex, qy + 1, 2, 2, accent);
                }
                break;
        }
        if (down)
        {
            c.Set(14, 18, Rgba.Hex("#ffd166"));
            c.Set(18, 17, Rgba.Hex("#ff9f40"));
        }
        c.Rim(0, 0, C, C, 0.12f, -0.2f);
        c.SelOutline(0, 0, C, C, Rgba.Outline, 0.75f);
    }
}
