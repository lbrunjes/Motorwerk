using System.IO.Compression;
using System.Text;

namespace Inheritance.Baker;

/// <summary>An RGBA colour for drawing. Parsed from "#rrggbb".</summary>
readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    public static readonly Rgba Clear = new(0, 0, 0, 0);
    public static readonly Rgba Outline = new(18, 14, 24);

    public static Rgba Hex(string hex)
    {
        var h = hex.TrimStart('#');
        return new(Convert.ToByte(h[..2], 16), Convert.ToByte(h[2..4], 16), Convert.ToByte(h[4..6], 16), h.Length >= 8 ? Convert.ToByte(h[6..8], 16) : (byte)255);
    }

    public Rgba Shade(float f) => f >= 0
        ? new((byte)(R + (255 - R) * f), (byte)(G + (255 - G) * f), (byte)(B + (255 - B) * f), A)
        : new((byte)(R * (1 + f)), (byte)(G * (1 + f)), (byte)(B * (1 + f)), A);

    public Rgba WithAlpha(byte a) => this with { A = a };

    public static Rgba Mix(Rgba a, Rgba b, float t) =>
        new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), (byte)(a.A + (b.A - a.A) * t));
}

/// <summary>A pixel canvas with the few drawing primitives the sprite generators need, and a PNG writer.</summary>
sealed class Canvas(int width, int height)
{
    readonly Rgba[] px = new Rgba[width * height];

    public int W => width;
    public int H => height;

    public Rgba Get(int x, int y) => x >= 0 && y >= 0 && x < width && y < height ? px[y * width + x] : Rgba.Clear;

    /// <summary>Sets a pixel, alpha-blending translucent colours over what's there.</summary>
    public void Set(int x, int y, Rgba c)
    {
        if (x < 0 || y < 0 || x >= width || y >= height || c.A == 0)
        {
            return;
        }
        if (c.A == 255)
        {
            px[y * width + x] = c;
            return;
        }
        var under = px[y * width + x];
        var a = c.A / 255f;
        var outA = a + under.A / 255f * (1 - a);
        px[y * width + x] = outA <= 0 ? Rgba.Clear : new(
            (byte)((c.R * a + under.R * under.A / 255f * (1 - a)) / outA),
            (byte)((c.G * a + under.G * under.A / 255f * (1 - a)) / outA),
            (byte)((c.B * a + under.B * under.A / 255f * (1 - a)) / outA),
            (byte)(outA * 255));
    }

    public void Rect(int x, int y, int w, int h, Rgba c)
    {
        for (var yy = y; yy < y + h; yy++)
        {
            for (var xx = x; xx < x + w; xx++)
            {
                Set(xx, yy, c);
            }
        }
    }

    /// <summary>Makes a rectangle fully transparent (cut-outs).</summary>
    public void Erase(int x, int y, int w, int h)
    {
        for (var yy = Math.Max(0, y); yy < Math.Min(height, y + h); yy++)
        {
            for (var xx = Math.Max(0, x); xx < Math.Min(width, x + w); xx++)
            {
                px[yy * width + xx] = Rgba.Clear;
            }
        }
    }

    public void EraseEllipse(float cx, float cy, float rx, float ry)
    {
        for (var y = (int)(cy - ry); y <= (int)(cy + ry) + 1; y++)
        {
            for (var x = (int)(cx - rx); x <= (int)(cx + rx) + 1; x++)
            {
                var dx = (x + 0.5f - cx) / rx;
                var dy = (y + 0.5f - cy) / ry;
                if (dx * dx + dy * dy <= 1)
                {
                    Erase(x, y, 1, 1);
                }
            }
        }
    }

    public void Frame(int x, int y, int w, int h, Rgba c)
    {
        Rect(x, y, w, 1, c);
        Rect(x, y + h - 1, w, 1, c);
        Rect(x, y, 1, h, c);
        Rect(x + w - 1, y, 1, h, c);
    }

    public void Ellipse(float cx, float cy, float rx, float ry, Rgba c)
    {
        for (var y = (int)(cy - ry); y <= (int)(cy + ry) + 1; y++)
        {
            for (var x = (int)(cx - rx); x <= (int)(cx + rx) + 1; x++)
            {
                var dx = (x + 0.5f - cx) / rx;
                var dy = (y + 0.5f - cy) / ry;
                if (dx * dx + dy * dy <= 1)
                {
                    Set(x, y, c);
                }
            }
        }
    }

    public void Line(int x0, int y0, int x1, int y1, Rgba c)
    {
        int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1, dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1, err = dx + dy;
        while (true)
        {
            Set(x0, y0, c);
            if (x0 == x1 && y0 == y1)
            {
                break;
            }
            var e2 = 2 * err;
            if (e2 >= dy)
            {
                err += dy;
                x0 += sx;
            }
            if (e2 <= dx)
            {
                err += dx;
                y0 += sy;
            }
        }
    }

    /// <summary>Copies another canvas in (alpha-blended).</summary>
    public void Blit(Canvas src, int ox, int oy)
    {
        for (var y = 0; y < src.H; y++)
        {
            for (var x = 0; x < src.W; x++)
            {
                Set(ox + x, oy + y, src.Get(x, y));
            }
        }
    }

    /// <summary>Draws a dark outline round every opaque shape within a cell, the pixel-art way.</summary>
    public void Outline(int ox, int oy, int w, int h, Rgba color)
    {
        var edge = new List<(int, int)>();
        for (var y = oy; y < oy + h; y++)
        {
            for (var x = ox; x < ox + w; x++)
            {
                if (Get(x, y).A > 0)
                {
                    continue;
                }
                bool Solid(int xx, int yy) => xx >= ox && yy >= oy && xx < ox + w && yy < oy + h && Get(xx, yy).A > 128;
                if (Solid(x + 1, y) || Solid(x - 1, y) || Solid(x, y + 1) || Solid(x, y - 1))
                {
                    edge.Add((x, y));
                }
            }
        }
        foreach (var (x, y) in edge)
        {
            Set(x, y, color);
        }
    }

    /// <summary>
    /// A selective outline: like <see cref="Outline"/>, but each outline pixel takes a dark version of the colour it
    /// borders, mixed towards <paramref name="ink"/>. Reads softer than pure black, and keeps colours apart.
    /// </summary>
    public void SelOutline(int ox, int oy, int w, int h, Rgba ink, float inkMix = 0.6f)
    {
        var edge = new List<(int, int, Rgba)>();
        for (var y = oy; y < oy + h; y++)
        {
            for (var x = ox; x < ox + w; x++)
            {
                if (Get(x, y).A > 0)
                {
                    continue;
                }
                Rgba? Solid(int xx, int yy) => xx >= ox && yy >= oy && xx < ox + w && yy < oy + h && Get(xx, yy).A > 128 ? Get(xx, yy) : null;
                // prefer the shape below or beside: the outline reads as the shape's own dark edge
                if ((Solid(x, y - 1) ?? Solid(x - 1, y) ?? Solid(x + 1, y) ?? Solid(x, y + 1)) is { } next)
                {
                    edge.Add((x, y, Rgba.Mix(next.Shade(-0.65f), ink, inkMix) with { A = 255 }));
                }
            }
        }
        foreach (var (x, y, c) in edge)
        {
            Set(x, y, c);
        }
    }

    /// <summary>
    /// Shades every opaque shape in a cell as if lit from above-left: pixels with open space above or to the left
    /// get lighter, pixels with open space below or to the right get darker. Turns flat fills into volumes.
    /// </summary>
    public void Rim(int ox, int oy, int w, int h, float light = 0.22f, float dark = -0.28f)
    {
        var changes = new List<(int, int, Rgba)>();
        bool Open(int x, int y) => x < ox || y < oy || x >= ox + w || y >= oy + h || Get(x, y).A < 128;
        for (var y = oy; y < oy + h; y++)
        {
            for (var x = ox; x < ox + w; x++)
            {
                var c = Get(x, y);
                if (c.A < 128)
                {
                    continue;
                }
                if (Open(x, y + 1) || Open(x + 1, y))
                {
                    changes.Add((x, y, c.Shade(dark)));
                }
                else if (Open(x, y - 1) || Open(x - 1, y))
                {
                    changes.Add((x, y, c.Shade(light)));
                }
            }
        }
        foreach (var (x, y, c) in changes)
        {
            px[y * width + x] = c;
        }
    }

    /// <summary>A rectangle with a lit top and left edge and a dark bottom and right edge: a raised panel.</summary>
    public void Bevel(int x, int y, int w, int h, Rgba c, float light = 0.25f, float dark = -0.3f)
    {
        Rect(x, y, w, h, c);
        Rect(x, y, w, 1, c.Shade(light));
        Rect(x, y + 1, 1, h - 1, c.Shade(light * 0.5f));
        Rect(x, y + h - 1, w, 1, c.Shade(dark));
        Rect(x + w - 1, y + 1, 1, h - 1, c.Shade(dark * 0.6f));
    }

    /// <summary>A rectangle sunk into the surface: dark top and left, lit bottom and right.</summary>
    public void Inset(int x, int y, int w, int h, Rgba c) => Bevel(x, y, w, h, c, -0.35f, 0.15f);

    static readonly int[] Bayer = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];

    /// <summary>True on the pixels of an ordered (4×4 Bayer) dither at coverage t (0..1).</summary>
    public static bool Dither(int x, int y, float t) => Bayer[(y & 3) * 4 + (x & 3)] < t * 16;

    /// <summary>A vertical gradient between two colours in a few bands, dithered at each band edge.</summary>
    public void Gradient(int x, int y, int w, int h, Rgba top, Rgba bottom, int bands = 4)
    {
        for (var yy = 0; yy < h; yy++)
        {
            var t = h <= 1 ? 0 : yy / (float)(h - 1) * bands;
            var band = Math.Min(bands - 1, (int)t);
            var frac = t - band;
            for (var xx = 0; xx < w; xx++)
            {
                var step = band + (Dither(x + xx, y + yy, frac) ? 1 : 0);
                Set(x + xx, y + yy, Rgba.Mix(top, bottom, Math.Min(1, step / (float)bands)));
            }
        }
    }

    /// <summary>
    /// A filled ellipse lit like a sphere from above-left, in a few flat bands (pixel art, not a smooth gradient),
    /// with a small specular highlight.
    /// </summary>
    public void Ball(float cx, float cy, float rx, float ry, Rgba c, bool shine = true)
    {
        for (var y = (int)(cy - ry); y <= (int)(cy + ry) + 1; y++)
        {
            for (var x = (int)(cx - rx); x <= (int)(cx + rx) + 1; x++)
            {
                var dx = (x + 0.5f - cx) / rx;
                var dy = (y + 0.5f - cy) / ry;
                var d = dx * dx + dy * dy;
                if (d > 1)
                {
                    continue;
                }
                var nz = MathF.Sqrt(1 - d);
                var lit = -dx * 0.5f - dy * 0.6f + nz * 0.62f;
                var shade = lit switch
                {
                    > 0.85f when shine => 0.55f,
                    > 0.6f => 0.18f,
                    > 0.2f => 0,
                    > -0.2f => -0.22f,
                    _ => -0.4f,
                };
                Set(x, y, c.Shade(shade));
            }
        }
    }

    /// <summary>
    /// Adds a soft glow for lights, screens and neon: strongest at the centre, falling off with the square of the
    /// distance, in a few steps dithered into each other (so it reads as pixel art, not a smooth airbrush).
    /// </summary>
    public void Glow(float cx, float cy, float r, Rgba c, byte alpha = 60)
    {
        for (var y = (int)(cy - r); y <= (int)(cy + r) + 1; y++)
        {
            for (var x = (int)(cx - r); x <= (int)(cx + r) + 1; x++)
            {
                var d = MathF.Sqrt(MathF.Pow(x + 0.5f - cx, 2) + MathF.Pow(y + 0.5f - cy, 2)) / r;
                if (d >= 1)
                {
                    continue;
                }
                var strength = (1 - d) * (1 - d) * 4;
                var step = (int)strength + (Dither(x, y, strength - (int)strength) ? 1 : 0);
                if (step > 0)
                {
                    Set(x, y, c.WithAlpha((byte)(alpha * step / 4)));
                }
            }
        }
    }

    /// <summary>Speckles a rectangle with lighter and darker pixels, seeded, for texture.</summary>
    public void Noise(int x, int y, int w, int h, Rgba baseColor, float amount, float density, Rng rng)
    {
        for (var yy = y; yy < y + h; yy++)
        {
            for (var xx = x; xx < x + w; xx++)
            {
                if (rng.Chance(density))
                {
                    Set(xx, yy, baseColor.Shade(rng.Range(-amount, amount)));
                }
            }
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Png());
        Console.WriteLine($"  {Path.GetFileName(path)} {width}x{height}");
    }

    /// <summary>Encodes the canvas as an RGBA PNG (no filtering, zlib-compressed).</summary>
    public byte[] Png()
    {
        var raw = new byte[height * (width * 4 + 1)];
        for (var y = 0; y < height; y++)
        {
            var row = y * (width * 4 + 1);
            raw[row] = 0;
            for (var x = 0; x < width; x++)
            {
                var c = px[y * width + x];
                var i = row + 1 + x * 4;
                raw[i] = c.R;
                raw[i + 1] = c.G;
                raw[i + 2] = c.B;
                raw[i + 3] = c.A;
            }
        }
        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            z.Write(raw);
        }
        using var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var header = new byte[13];
        WriteInt(header, 0, width);
        WriteInt(header, 4, height);
        header[8] = 8;  // bit depth
        header[9] = 6;  // RGBA
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", compressed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    static void WriteInt(byte[] b, int at, int v)
    {
        b[at] = (byte)(v >> 24);
        b[at + 1] = (byte)(v >> 16);
        b[at + 2] = (byte)(v >> 8);
        b[at + 3] = (byte)v;
    }

    static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        WriteInt(len, 0, data.Length);
        s.Write(len);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        s.Write(data);
        var crc = new byte[4];
        WriteInt(crc, 0, (int)Crc32([.. typeBytes, .. data]));
        s.Write(crc);
    }

    static readonly uint[] CrcTable = [.. Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++)
        {
            c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }
        return c;
    })];

    static uint Crc32(byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        }
        return c ^ 0xFFFFFFFFu;
    }
}
