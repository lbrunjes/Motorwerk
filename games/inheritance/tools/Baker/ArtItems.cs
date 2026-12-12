using System.Text;

namespace Inheritance.Baker;

static partial class Art
{
    /// <summary>One icon per item def, sized to its inventory footprint (32 px a cell), shelf-packed into one sheet
    /// with a frame-list JSON. Frame i is Book.ItemList[i].</summary>
    static void Items(string png, string json)
    {
        const int width = 512;
        var defs = Book.Current.ItemList;
        var placements = new List<(int X, int Y, int W, int H)>();
        int x = 0, y = 0, rowH = 0;
        foreach (var d in defs)
        {
            var (w, h) = (d.W * C, d.H * C);
            if (x + w > width)
            {
                x = 0;
                y += rowH;
                rowH = 0;
            }
            placements.Add((x, y, w, h));
            x += w;
            rowH = Math.Max(rowH, h);
        }
        var canvas = new Canvas(width, y + rowH);
        for (var i = 0; i < defs.Count; i++)
        {
            var (px, py, w, h) = placements[i];
            var cell = new Canvas(w, h);
            Icon(cell, defs[i], w, h);
            cell.Rim(0, 0, w, h, 0.15f, -0.2f);
            cell.SelOutline(0, 0, w, h, Rgba.Outline);
            canvas.Blit(cell, px, py);
        }
        canvas.Save(png);
        var sb = new StringBuilder("{\n  \"frames\": [\n");
        sb.AppendJoin(",\n", placements.Select((p, i) => $"    {{ \"filename\": \"{defs[i].Id}\", \"frame\": {{ \"x\": {p.X}, \"y\": {p.Y}, \"w\": {p.W}, \"h\": {p.H} }} }}"));
        sb.Append("\n  ]\n}\n");
        File.WriteAllText(json, sb.ToString());
    }

    static void Icon(Canvas c, ItemDef d, int w, int h)
    {
        var col = Rgba.Hex(d.Color);
        var dark = col.Shade(-0.4f);
        var light = col.Shade(0.35f);
        var steel = Rgba.Hex("#5d6370");
        var black = Rgba.Hex("#23252e");
        var wood = Rgba.Hex("#7a4e2d");
        var energy = d.Weapon?.Type == "energy";
        var (cx, cy) = (w / 2, h / 2);
        switch (d.Icon)
        {
            case "pistol" or "pistol_small":
                {
                    var small = d.Icon == "pistol_small";
                    var len = small ? 20 : 36;
                    var x0 = cx - len / 2 - (small ? 1 : 2);
                    var y0 = cy - (small ? 7 : 9);
                    Handgun(c, x0, y0, len, small ? 4 : 7, col, black);
                    if (energy)
                    {
                        // an energy cell where the barrel would be, and a glowing emitter
                        c.Rect(x0 + 8, y0 + 2, len - 14, 2, Rgba.Hex("#5ae6ff"));
                        c.Glow(x0 + len + 1, y0 + 3, 4, Rgba.Hex("#5ae6ff"), 90);
                        c.Rect(x0 + len, y0 + 2, 2, 3, Rgba.Hex("#c8f8ff"));
                    }
                    break;
                }
            case "smg":
                {
                    var y0 = cy - 10;
                    // stock (folded wire), receiver, barrel shroud with vents, magazine, grip
                    c.Rect(8, y0 + 4, 14, 2, steel);
                    c.Rect(8, y0 + 4, 2, 10, steel);
                    c.Rect(8, y0 + 12, 12, 2, steel);
                    c.Bevel(20, y0, 46, 13, col);
                    c.Rect(26, y0 - 3, 30, 3, black);
                    c.Rect(28, y0 - 2, 2, 1, steel);
                    c.Rect(52, y0 - 2, 2, 1, steel);
                    c.Bevel(66, y0 + 2, 18, 8, black);
                    for (var x = 68; x < 82; x += 4)
                    {
                        c.Rect(x, y0 + 5, 2, 2, Rgba.Hex("#0d0f12"));
                    }
                    c.Rect(84, y0 + 4, 4, 4, Rgba.Hex("#0d0f12"));
                    c.Bevel(46, y0 + 13, 8, 22, black);
                    c.Rect(47, y0 + 16, 6, 1, steel);
                    Grip(c, 26, y0 + 13, 7, 14, black);
                    c.Rect(34, y0 + 13, 1, 6, steel);
                    c.Rect(34, y0 + 18, 8, 1, steel);
                    c.Rect(37, y0 + 13, 1, 3, Rgba.Hex("#9aa4b0"));
                    break;
                }
            case "rifle":
                {
                    var y0 = cy - 8;
                    // stock, receiver, long barrel with muzzle brake, curved magazine, scope
                    Stock(c, 6, y0, 32, 16, black);
                    c.Bevel(38, y0, 54, 13, col);
                    c.Rect(40, y0 + 4, 20, 1, col.Shade(-0.3f));
                    c.Bevel(92, y0 + 3, 40, 7, col.Shade(-0.15f));
                    c.Rect(132, y0 + 5, 18, 3, black);
                    c.Bevel(150, y0 + 3, 7, 7, black);
                    c.Rect(152, y0 + 5, 1, 3, Rgba.Hex("#0d0f12"));
                    for (var i = 0; i < 18; i++)
                    {
                        c.Rect(70 + i / 3, y0 + 13 + i, 9, 1, black);
                    }
                    Grip(c, 48, y0 + 13, 8, 14, black);
                    c.Rect(57, y0 + 13, 1, 5, steel);
                    c.Rect(57, y0 + 17, 8, 1, steel);
                    // scope
                    c.Rect(56, y0 - 4, 2, 4, black);
                    c.Rect(78, y0 - 4, 2, 4, black);
                    c.Bevel(48, y0 - 10, 40, 7, Rgba.Hex("#2a2d3a"));
                    c.Rect(86, y0 - 9, 3, 5, Rgba.Hex("#5ae6ff"));
                    c.Set(87, y0 - 8, Rgba.Hex("#e8fbff"));
                    break;
                }
            case "shotgun":
                {
                    var y0 = cy - 6;
                    Stock(c, 6, y0, 40, 12, wood);
                    c.Bevel(46, y0, 30, 10, Rgba.Hex("#3e4452"));
                    c.Rect(76, y0 + 1, 78, 4, Rgba.Hex("#4a505e"));
                    c.Rect(76, y0 + 1, 78, 1, Rgba.Hex("#8a909e"));
                    c.Rect(76, y0 + 6, 66, 3, Rgba.Hex("#2f3440"));
                    // the pump: grooved wood
                    c.Bevel(92, y0 + 4, 30, 7, wood);
                    for (var x = 96; x < 120; x += 4)
                    {
                        c.Rect(x, y0 + 5, 1, 5, wood.Shade(-0.35f));
                    }
                    c.Rect(152, y0, 2, 2, Rgba.Hex("#c9d2e0"));
                    c.Rect(56, y0 + 10, 1, 4, steel);
                    c.Rect(56, y0 + 13, 8, 1, steel);
                    break;
                }
            case "knife" or "blade" or "katana":
                {
                    var grip = d.Icon == "katana" ? 30 : d.Icon == "blade" ? 22 : 18;
                    var bladeTop = 4;
                    var guardY = h - grip - 5;
                    var edge = d.Icon == "blade" ? col : Rgba.Hex("#c9d2e0");
                    var bw = d.Icon == "knife" ? 6 : 5;
                    if (d.Icon == "blade")
                    {
                        c.Glow(cx, (bladeTop + guardY) / 2f, 12, col, 50);
                    }
                    // blade: a tip, a lit edge, a fuller down the middle
                    for (var y = bladeTop; y < guardY; y++)
                    {
                        var wHere = Math.Min(bw, 1 + (y - bladeTop) / 2);
                        c.Rect(cx - 2, y, wHere, 1, edge.Shade(-0.15f));
                        c.Set(cx - 2, y, edge.Shade(0.6f));
                    }
                    c.Rect(cx, bladeTop + 8, 1, guardY - bladeTop - 10, edge.Shade(d.Icon == "blade" ? 0.5f : -0.35f));
                    // guard, wrapped grip, pommel
                    c.Bevel(cx - 7, guardY, 15, 4, d.Icon == "katana" ? Rgba.Hex("#c9a227") : steel);
                    var wrap = d.Icon == "blade" ? Rgba.Hex("#1b1b22") : Rgba.Hex("#3a2020");
                    c.Rect(cx - 2, guardY + 4, 5, grip, wrap);
                    for (var y = guardY + 5; y < guardY + 4 + grip; y += 3)
                    {
                        c.Set(cx - 1, y, wrap.Shade(0.5f));
                        c.Set(cx + 1, y + 1, wrap.Shade(0.5f));
                    }
                    c.Bevel(cx - 3, guardY + 4 + grip, 7, 3, d.Icon == "katana" ? Rgba.Hex("#c9a227") : steel);
                    break;
                }
            case "baton":
                {
                    c.Glow(cx, 9, 9, Rgba.Hex("#5ae6ff"), 70);
                    c.Bevel(cx - 3, 8, 7, h - 22, Rgba.Hex("#2a2d3a"));
                    c.Bevel(cx - 3, 8, 7, 18, col);
                    c.Rect(cx - 3, 24, 7, 2, col.Shade(-0.4f));
                    c.Rect(cx - 2, 4, 1, 4, Rgba.Hex("#c9d2e0"));
                    c.Rect(cx + 2, 4, 1, 4, Rgba.Hex("#c9d2e0"));
                    c.Line(cx - 1, 3, cx + 1, 1, Rgba.Hex("#e8fbff"));
                    for (var y = h - 34; y < h - 14; y += 3)
                    {
                        c.Rect(cx - 3, y, 7, 1, Rgba.Hex("#15171d"));
                    }
                    c.Bevel(cx - 4, h - 14, 9, 6, Rgba.Hex("#3e4452"));
                    break;
                }
            case "knuckles":
                c.Bevel(5, 17, 22, 7, col);
                for (var i = 0; i < 4; i++)
                {
                    c.Ball(8.5f + i * 5, 12.5f, 3, 3.5f, col);
                    c.EraseEllipse(8.5f + i * 5, 12.5f, 1.3f, 1.6f);
                }
                c.Rect(9, 24, 14, 2, dark);
                break;
            case "suit" or "jacket" or "vest":
                Garment(c, d.Icon, w, h, col);
                break;
            case "helmet":
                c.Ball(cx, cy + 4, 24, 21, col);
                c.Erase(cx - 26, cy + 13, 52, 22);
                c.Rect(cx - 24, cy + 11, 48, 3, col.Shade(-0.35f));
                // visor: a dark band with a glint
                c.Rect(cx - 17, cy + 1, 34, 8, Rgba.Hex("#0f2a33"));
                c.Rect(cx - 17, cy + 1, 34, 3, Rgba.Hex("#36e0ff").WithAlpha(230));
                c.Rect(cx - 13, cy + 2, 6, 1, Rgba.Hex("#e8fbff"));
                c.Rect(cx + 16, cy - 8, 3, 8, Rgba.Hex("#2a2d3a"));
                c.Set(cx + 17, cy - 9, Rgba.Hex("#ff3355"));
                break;
            case "medkit":
                c.Bevel(cx - 9, 7, 18, 4, Rgba.Hex("#3e4452"));
                c.Erase(cx - 6, 9, 12, 2);
                c.Bevel(7, 11, w - 14, h - 20, col);
                c.Rect(7, 22, w - 14, 1, col.Shade(-0.25f));
                c.Bevel(cx - 4, cy - 9, 8, 24, Rgba.Hex("#d83838"));
                c.Bevel(cx - 12, cy - 1, 24, 8, Rgba.Hex("#d83838"));
                c.Rect(cx - 4, cy - 1, 8, 8, Rgba.Hex("#d83838"));
                c.Rect(10, 21, 4, 3, Rgba.Hex("#9aa4b0"));
                c.Rect(w - 14, 21, 4, 3, Rgba.Hex("#9aa4b0"));
                break;
            case "patch":
                c.Bevel(5, 7, 22, 18, Rgba.Hex("#e8d8c8"));
                c.Bevel(10, 11, 12, 10, Rgba.Hex("#ffffff"));
                c.Rect(15, 12, 2, 8, col);
                c.Rect(12, 15, 8, 2, col);
                for (var x = 7; x < 26; x += 3)
                {
                    c.Set(x, 9, Rgba.Hex("#c8b8a8"));
                    c.Set(x, 22, Rgba.Hex("#c8b8a8"));
                }
                break;
            case "vial":
                c.Rect(15, 26, 2, 4, Rgba.Hex("#c9d2e0"));
                c.Rect(11, 6, 10, 21, Rgba.Hex("#e8e6e3").WithAlpha(110));
                c.Rect(12, 13, 8, 13, col);
                c.Rect(12, 13, 8, 1, col.Shade(0.5f));
                c.Rect(12, 7, 1, 18, Rgba.Hex("#ffffff").WithAlpha(200));
                c.Bevel(10, 3, 12, 4, Rgba.Hex("#3e4452"));
                c.Glow(16, 19, 7, col, 40);
                break;
            case "box":
                // a takeout box: trapezoid, folded lid, wire handle, chopsticks
                for (var y = 0; y < 16; y++)
                {
                    c.Rect(8 - y / 5, 12 + y, 16 + y / 5 * 2, 1, col);
                }
                c.Rect(7, 12, 18, 3, light);
                c.Line(10, 12, 16, 5, Rgba.Hex("#9aa4b0"));
                c.Line(16, 5, 22, 12, Rgba.Hex("#9aa4b0"));
                c.Bevel(12, 17, 8, 6, Rgba.Hex("#b3263c"));
                c.Line(20, 3, 27, 13, Rgba.Hex("#d9b77a"));
                c.Line(22, 3, 28, 12, Rgba.Hex("#c8a066"));
                break;
            case "deck":
                {
                    c.Bevel(4, 8, w - 8, h - 16, Rgba.Hex("#2a2d3a"));
                    c.Inset(8, 12, w - 44, h - 26, Rgba.Hex("#0d1b2a"));
                    c.Glow(8 + (w - 44) / 2f, 12 + (h - 26) / 2f, 26, col, 40);
                    var rng = new Rng("deck");
                    for (var y = 15; y < h - 16; y += 3)
                    {
                        c.Rect(10 + rng.Range(0, 4), y, rng.Range(8, w - 58), 1, y % 2 == 0 ? col : Rgba.Hex("#7dff9a"));
                    }
                    for (var kx = w - 32; kx < w - 9; kx += 5)
                    {
                        for (var ky = 14; ky < h - 13; ky += 5)
                        {
                            c.Bevel(kx, ky, 4, 4, Rgba.Hex("#9aa4b0"));
                        }
                    }
                    c.Set(w - 10, 11, Rgba.Hex("#7dff9a"));
                    c.Line(4, h - 12, 0, h - 4, Rgba.Hex("#ffd166"));
                    break;
                }
            case "picks":
                c.Bevel(cx - 7, 6, 14, 30, Rgba.Hex("#3a2a24"));
                c.Rect(cx - 7, 14, 14, 2, Rgba.Hex("#2a1a14"));
                c.Rect(cx - 5, 36, 1, 22, col);
                c.Rect(cx - 2, 36, 1, 20, col);
                c.Rect(cx + 1, 36, 1, 23, col);
                c.Rect(cx + 4, 36, 1, 18, col);
                c.Rect(cx - 6, 57, 2, 1, col);
                c.Rect(cx + 1, 58, 2, 1, col);
                c.Rect(cx + 4, 53, 2, 2, col);
                c.Rect(cx - 2, 9, 4, 3, Rgba.Hex("#7dff9a"));
                break;
            case "toolkit":
                c.Bevel(cx - 11, 8, 22, 5, Rgba.Hex("#3e4452"));
                c.Erase(cx - 8, 10, 16, 3);
                c.Bevel(6, 14, w - 12, h - 22, col);
                c.Rect(6, 22, w - 12, 2, col.Shade(-0.35f));
                c.Bevel(12, 20, 6, 5, Rgba.Hex("#c9d2e0"));
                c.Bevel(w - 18, 20, 6, 5, Rgba.Hex("#c9d2e0"));
                // a wrench across the lid
                c.Line(16, h - 14, w - 20, 30, Rgba.Hex("#9aa4b0"));
                c.Line(16, h - 13, w - 20, 31, Rgba.Hex("#6c757d"));
                c.Ellipse(w - 19, 30, 3, 3, Rgba.Hex("#9aa4b0"));
                c.EraseEllipse(w - 18, 29, 1.5f, 1.5f);
                break;
            case "chip":
                // a data shard: a faceted crystal in a dark socket
                c.Glow(16, 14, 12, col, 50);
                c.Bevel(9, 20, 14, 8, Rgba.Hex("#2a2d3a"));
                for (var x = 10; x < 22; x += 3)
                {
                    c.Rect(x, 27, 2, 3, Rgba.Hex("#ffd166"));
                }
                for (var y = 0; y < 16; y++)
                {
                    var half = y < 6 ? y : Math.Max(1, 6 - (y - 6) / 3);
                    c.Rect(16 - half, 4 + y, half * 2, 1, col);
                    c.Rect(16 - half, 4 + y, 1, 1, col.Shade(0.5f));
                    c.Rect(16, 4 + y, half, 1, col.Shade(-0.2f));
                }
                break;
            case "card":
                c.Bevel(3, 8, 26, 17, col);
                c.Rect(3, 11, 26, 3, Rgba.Hex("#1b1b22"));
                c.Bevel(6, 17, 6, 5, Rgba.Hex("#ffd166"));
                c.Rect(8, 18, 1, 3, Rgba.Hex("#c9a227"));
                c.Rect(15, 18, 10, 1, light);
                c.Rect(15, 20, 7, 1, light);
                break;
            case "stick":
                c.Bevel(11, 4, 10, 24, col);
                c.Rect(12, 5, 2, 22, col.Shade(0.45f));
                c.Bevel(11, 4, 10, 6, Rgba.Hex("#2a2d3a"));
                c.Set(16, 7, Rgba.Hex("#7dff9a"));
                c.Rect(11, 20, 10, 2, col.Shade(-0.35f));
                break;
            case "ring":
                c.Ball(16, 19, 9, 8, col);
                c.EraseEllipse(16, 19, 5, 4);
                c.Rect(13, 8, 6, 4, Rgba.Hex("#c9a227"));
                c.Ball(16, 7, 4, 4, Rgba.Hex("#ff3355"));
                break;
            case "photo":
                c.Bevel(4, 4, 24, 24, Rgba.Hex("#ece8e0"));
                c.Gradient(6, 6, 20, 15, Rgba.Hex("#5a7aa8"), col, 3);
                c.Ball(12, 14, 3, 3, Rgba.Hex("#d9a066"), false);
                c.Rect(9, 17, 6, 4, Rgba.Hex("#3a4a6b"));
                c.Ball(20, 13, 3, 3, Rgba.Hex("#a8704a"), false);
                c.Rect(17, 16, 6, 5, Rgba.Hex("#7a2d3e"));
                c.Line(22, 5, 27, 10, Rgba.Hex("#c8c0b0"));
                break;
            case "parts":
                {
                    Gear(c, cx - (w > 32 ? 12 : 4), cy, w > 32 ? 9 : 8, col);
                    if (w > 32)
                    {
                        c.Bevel(cx + 2, cy - 7, 22, 13, Rgba.Hex("#2d6b45"));
                        for (var x = cx + 5; x < cx + 22; x += 4)
                        {
                            c.Rect(x, cy - 4, 2, 2, Rgba.Hex("#ffd166"));
                            c.Bevel(x, cy + 1, 3, 3, Rgba.Hex("#1b1b22"));
                        }
                        c.Line(cx - 4, cy + 10, cx + 8, cy + 12, Rgba.Hex("#ff3355"));
                    }
                    else
                    {
                        c.Line(20, 26, 29, 18, Rgba.Hex("#ffd166"));
                        c.Rect(3, 4, 7, 4, Rgba.Hex("#9aa4b0"));
                    }
                    break;
                }
            case "idol":
                c.Glow(16, 14, 12, col, 45);
                c.Ball(16, 13, 7, 8, col);
                c.Rect(9, 21, 14, 28, col.Shade(-0.1f));
                c.Ball(16, 30, 9, 10, col, false);
                c.Bevel(7, 50, 18, 8, Rgba.Hex("#3a2a24"));
                c.Rect(13, 11, 2, 2, Rgba.Hex("#ffffff"));
                c.Rect(18, 11, 2, 2, Rgba.Hex("#ffffff"));
                c.Rect(14, 16, 4, 1, col.Shade(-0.4f));
                break;
            default:
                c.Bevel(4, 4, w - 8, h - 8, col);
                break;
        }
    }

    /// <summary>A handgun in profile, facing right: slide with serrations and sights, frame, trigger guard, angled grip.</summary>
    static void Handgun(Canvas c, int x0, int y0, int len, int slideH, Rgba col, Rgba grip)
    {
        c.Bevel(x0, y0, len, slideH, col);
        for (var x = x0 + 2; x < x0 + 7; x += 2)
        {
            c.Rect(x, y0 + 1, 1, slideH - 2, col.Shade(-0.3f));
        }
        c.Rect(x0 + 1, y0 - 1, 2, 1, col.Shade(-0.3f));
        c.Set(x0 + len - 2, y0 - 1, col.Shade(-0.3f));
        c.Rect(x0 + len, y0 + 1, 2, 2, Rgba.Hex("#0d0f12"));
        c.Rect(x0 + 2, y0 + slideH, len - 6, 2, col.Shade(-0.25f));
        var gripLen = len > 24 ? 14 : 9;
        Grip(c, x0 + 2, y0 + slideH + 2, len > 24 ? 8 : 6, gripLen, grip);
        var tg = x0 + (len > 24 ? 11 : 8);
        c.Rect(tg, y0 + slideH + 2, 1, 4, col.Shade(-0.2f));
        c.Rect(tg, y0 + slideH + 5, len > 24 ? 8 : 5, 1, col.Shade(-0.2f));
        c.Set(tg + 2, y0 + slideH + 3, Rgba.Hex("#9aa4b0"));
    }

    /// <summary>A pistol grip raked back, with a texture of lit dots.</summary>
    static void Grip(Canvas c, int x, int y, int w, int h, Rgba col)
    {
        for (var i = 0; i < h; i++)
        {
            c.Rect(x - i / 4, y + i, w, 1, col);
            if (i % 3 == 1)
            {
                c.Set(x - i / 4 + 2, y + i, col.Shade(0.35f));
                c.Set(x - i / 4 + 4, y + i, col.Shade(0.35f));
            }
        }
    }

    /// <summary>A long gun's stock: thin at the wrist, deep at the butt, with a dark butt plate.</summary>
    static void Stock(Canvas c, int x, int y, int w, int h, Rgba col)
    {
        for (var i = 0; i < w; i++)
        {
            var depth = h - (h / 2) * i / w;
            c.Rect(x + i, y + 1, 1, depth, col);
            c.Set(x + i, y + 1, col.Shade(0.3f));
        }
        c.Rect(x, y + 1, 3, h, Rgba.Hex("#15171d"));
    }

    /// <summary>A gear: a shaded disc with teeth and a hole.</summary>
    static void Gear(Canvas c, int cx, int cy, float r, Rgba col)
    {
        for (var k = 0; k < 8; k++)
        {
            var a = k * MathF.PI / 4;
            c.Rect((int)(cx + MathF.Cos(a) * r) - 1, (int)(cy + MathF.Sin(a) * r) - 1, 3, 3, col.Shade(-0.1f));
        }
        c.Ball(cx, cy, r, r, col);
        c.EraseEllipse(cx, cy, r * 0.35f, r * 0.35f);
    }

    /// <summary>Body armour and clothes laid flat: shoulders, sleeves (not on a vest), collar or lapels, folds.</summary>
    static void Garment(Canvas c, string kind, int w, int h, Rgba col)
    {
        var cx = w / 2;
        var sleeves = kind != "vest";
        var top = 8;
        // body, flaring a little at the hem
        for (var y = top; y < h - 5; y++)
        {
            var inset = y < top + 6 ? 10 - (y - top) : Math.Max(4, 12 - (y - top) / 8);
            c.Rect(inset + (sleeves ? 6 : 0), y, w - 2 * (inset + (sleeves ? 6 : 0)), 1, col);
        }
        if (sleeves)
        {
            for (var y = top + 4; y < h - 26; y++)
            {
                var slant = (y - top) / 6;
                c.Rect(4 + slant / 2, y, 10, 1, col.Shade(-0.12f));
                c.Rect(w - 14 - slant / 2, y, 10, 1, col.Shade(-0.12f));
            }
            c.Rect(5 + (h - 26 - top) / 12, h - 27, 10, 2, col.Shade(-0.35f));
            c.Rect(w - 15 - (h - 26 - top) / 12, h - 27, 10, 2, col.Shade(-0.35f));
        }
        // neck opening and lapels / collar
        c.EraseEllipse(cx, top, 7, 5);
        var lapel = col.Shade(kind == "suit" ? 0.2f : 0.15f);
        for (var i = 0; i < 16; i++)
        {
            c.Set(cx - 7 + i / 2, top + 2 + i, lapel);
            c.Set(cx + 7 - i / 2, top + 2 + i, lapel);
        }
        switch (kind)
        {
            case "suit":
                for (var y = top + 4; y < top + 18; y++)
                {
                    var half = (top + 18 - y) / 3;
                    c.Rect(cx - half, y, half * 2, 1, Rgba.Hex("#e8e6e3"));
                }
                c.Rect(cx - 1, top + 5, 2, 12, Rgba.Hex("#b3263c"));
                for (var y = top + 24; y < h - 10; y += 10)
                {
                    c.Set(cx + 2, y, col.Shade(0.4f));
                }
                break;
            case "jacket":
                c.Rect(cx, top + 4, 1, h - top - 9, Rgba.Hex("#c9d2e0"));
                c.Rect(16, h - 30, 14, 2, col.Shade(-0.3f));
                c.Rect(w - 30, h - 30, 14, 2, col.Shade(-0.3f));
                break;
            default:
                // vest: plates and straps
                c.Bevel(14, top + 14, w - 28, 22, col.Shade(0.15f));
                c.Bevel(14, top + 40, w - 28, 22, col.Shade(0.1f));
                foreach (var x in new[] { 22, w - 26 })
                {
                    c.Rect(x, top + 10, 4, h - top - 18, Rgba.Hex("#2a2d3a"));
                    c.Rect(x, top + 28, 4, 3, Rgba.Hex("#9aa4b0"));
                }
                c.Rect(16, top + 64, w - 32, 4, Rgba.Hex("#e0a81c"));
                break;
        }
        // a couple of folds
        c.Line(cx - 14, h - 8, cx - 10, h - 30, col.Shade(-0.2f));
        c.Line(cx + 14, h - 8, cx + 11, h - 26, col.Shade(-0.2f));
    }

    static void Icon(string path)
    {
        var c = new Canvas(64, 64);
        c.Rect(0, 0, 64, 64, Rgba.Hex("#0b0820"));
        c.Rect(16, 18, 32, 46, Rgba.Hex("#2b2d42"));
        for (var y = 24; y < 60; y += 6)
        {
            for (var x = 20; x < 44; x += 6)
            {
                c.Rect(x, y, 3, 3, Rgba.Hex(y < 40 ? "#ff6a1f" : "#ffd166"));
            }
        }
        // a crown over the tower: the inheritance
        c.Rect(18, 6, 28, 8, Rgba.Hex("#ffd166"));
        foreach (var x in new[] { 18, 28, 38 })
        {
            c.Rect(x, 0, 8, 7, Rgba.Hex("#ffd166"));
        }
        c.Rect(30, 8, 4, 3, Rgba.Hex("#ff3355"));
        c.Line(8, 60, 56, 12, Rgba.Hex("#ff3355"));
        c.Line(8, 61, 56, 13, Rgba.Hex("#ff3355"));
        c.Save(path);
    }
}
