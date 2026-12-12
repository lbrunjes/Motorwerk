using System.Numerics;
using Motorwerk;

namespace Platformer;

/// <summary>A camera: which world point is at the middle of an area of the screen, and how many pixels a world unit is.</summary>
public readonly record struct View(Vector2 Center, float Zoom, RectF Area)
{
    public Vector2 ToScreen(Vector2 world) => (world - Center) * Zoom + Area.Center;

    public Vector2 ToWorld(Vector2 screen) => (screen - Area.Center) / Zoom + Center;

    /// <summary>The world rectangle the area shows.</summary>
    public RectF Visible => new(ToWorld(Area.Position), Area.Size / Zoom);
}

/// <summary>
/// Draws shapes in a local frame placed in the world, then through a camera. The renderer only fills
/// rectangles, so triangles (and with them rotated rectangles, thick lines and flags) are filled as thin
/// horizontal strips on screen. A local point p lands at Origin + Pivot + rotate(p * Scale - Pivot) in the world.
/// Fade mixes every colour towards FadeTo, to look see-through without overlapping strips showing.
/// </summary>
public sealed record Pen(IRenderer R, View View, Vector2 Origin, Vector2 Scale, float Rotation = 0, Vector2 Pivot = default, float Fade = 0, Color FadeTo = default)
{
    /// <summary>A pen drawing straight in world coordinates.</summary>
    public static Pen World(IRenderer r, View view) => new(r, view, Vector2.Zero, Vector2.One);

    public Vector2 Map(Vector2 local)
    {
        var q = local * Scale;
        if (Rotation != 0)
        {
            var (sin, cos) = MathF.SinCos(Rotation);
            var d = q - Pivot;
            q = Pivot + new Vector2(d.X * cos - d.Y * sin, d.X * sin + d.Y * cos);
        }
        return View.ToScreen(Origin + q);
    }

    /// <summary>How many screen pixels a local length is.</summary>
    public float Px(float length) => length * (MathF.Abs(Scale.X) + MathF.Abs(Scale.Y)) / 2 * View.Zoom;

    public Color Tint(Color c) => Fade <= 0 ? c : Mix(c, FadeTo with { A = c.A }, Fade);

    public static Color Mix(Color a, Color b, float t) => new(
        (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t),
        (byte)(a.B + (b.B - a.B) * t),
        (byte)(a.A + (b.A - a.A) * t));

    /// <summary>Lightens (amount &gt; 0) or darkens (amount &lt; 0) a colour.</summary>
    public static Color Shade(Color c, float amount)
    {
        byte F(byte v) => (byte)MathF.Round(amount < 0 ? v * (1 + amount) : v + (255 - v) * amount);
        return new(F(c.R), F(c.G), F(c.B), c.A);
    }

    public static Color Alpha(Color c, float alpha) => c with { A = (byte)Math.Clamp(c.A * alpha, 0, 255) };

    public void Fill(float x, float y, float w, float h, Color c)
    {
        if (Rotation != 0)
        {
            Quad(new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h), c);
            return;
        }
        var a = Map(new(x, y));
        var b = Map(new(x + w, y + h));
        R.FillRect(new RectF(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Abs(b.X - a.X), MathF.Abs(b.Y - a.Y)), Tint(c));
    }

    /// <summary>A one-pixel outline (unrotated pens only).</summary>
    public void Stroke(float x, float y, float w, float h, Color c)
    {
        var a = Map(new(x, y));
        var b = Map(new(x + w, y + h));
        R.StrokeRect(new RectF(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Abs(b.X - a.X), MathF.Abs(b.Y - a.Y)), Tint(c));
    }

    /// <summary>A rectangle with rounded corners (square corners while rotated: too small to notice mid-tumble).</summary>
    public void RoundRect(float x, float y, float w, float h, float radius, Color c)
    {
        radius = MathF.Min(radius, MathF.Min(w, h) / 2);
        if (Rotation != 0 || Px(radius) < 1)
        {
            Fill(x, y, w, h, c);
            return;
        }
        Fill(x + radius, y, w - radius * 2, h, c);
        Fill(x, y + radius, radius, h - radius * 2, c);
        Fill(x + w - radius, y + radius, radius, h - radius * 2, c);
        foreach (var corner in new Vector2[] { new(x + radius, y + radius), new(x + w - radius, y + radius), new(x + radius, y + h - radius), new(x + w - radius, y + h - radius) })
        {
            Disc(corner, radius, c);
        }
    }

    public void Disc(Vector2 center, float radius, Color c)
    {
        var s = Map(center);
        var r = Px(radius);
        if (r < 0.75f)
        {
            R.FillRect(new RectF(s.X - 0.75f, s.Y - 0.75f, 1.5f, 1.5f), Tint(c));
            return;
        }
        var rows = Math.Clamp((int)MathF.Ceiling(r), 2, 24);
        var step = r * 2 / rows;
        for (var i = 0; i < rows; i++)
        {
            var y = -r + i * step;
            var mid = y + step / 2;
            var half = MathF.Sqrt(MathF.Max(0, r * r - mid * mid));
            R.FillRect(new RectF(s.X - half, s.Y + y, half * 2, step), Tint(c));
        }
    }

    /// <summary>A thick line with round ends.</summary>
    public void Line(Vector2 a, Vector2 b, float width, Color c, bool round = true)
    {
        var d = b - a;
        if (d.LengthSquared() > 1e-6f)
        {
            var n = Vector2.Normalize(new Vector2(-d.Y, d.X)) * width / 2;
            Quad(a + n, b + n, b - n, a - n, c);
        }
        if (round)
        {
            Disc(a, width / 2, c);
            Disc(b, width / 2, c);
        }
    }

    /// <summary>A circle outline, as short straight pieces.</summary>
    public void Ring(Vector2 center, float radius, float width, Color c)
    {
        const int pieces = 24;
        for (var i = 0; i < pieces; i++)
        {
            var (s0, c0) = MathF.SinCos(i * MathF.Tau / pieces);
            var (s1, c1) = MathF.SinCos((i + 1) * MathF.Tau / pieces);
            Line(center + new Vector2(c0, s0) * radius, center + new Vector2(c1, s1) * radius, width, c, round: false);
        }
    }

    public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
    {
        Tri(a, b, c, color);
        Tri(a, c, d, color);
    }

    /// <summary>A filled triangle, as horizontal strips about a screen pixel high.</summary>
    public void Tri(Vector2 p0, Vector2 p1, Vector2 p2, Color c)
    {
        var pts = new[] { Map(p0), Map(p1), Map(p2) };
        Array.Sort(pts, (u, v) => u.Y.CompareTo(v.Y));
        var (a, b, d) = (pts[0], pts[1], pts[2]);
        var height = d.Y - a.Y;
        if (height < 0.05f)
        {
            return;
        }
        var color = Tint(c);
        var rows = Math.Clamp((int)MathF.Ceiling(height), 1, 64);
        var step = height / rows;
        float At(Vector2 from, Vector2 to, float y) => to.Y - from.Y < 1e-4f ? to.X : from.X + (to.X - from.X) * (y - from.Y) / (to.Y - from.Y);
        for (var i = 0; i < rows; i++)
        {
            var y = a.Y + i * step;
            var mid = y + step / 2;
            var x0 = At(a, d, mid);
            var x1 = mid < b.Y ? At(a, b, mid) : At(b, d, mid);
            R.FillRect(new RectF(MathF.Min(x0, x1), y, MathF.Abs(x1 - x0), step), color);
        }
    }

    /// <summary>A dashed outline of a rectangle (dash and gap in local units).</summary>
    public void Dashed(float x, float y, float w, float h, float thick, float dash, float gap, Color c)
    {
        for (var t = 0f; t < w; t += dash + gap)
        {
            var len = MathF.Min(dash, w - t);
            Fill(x + t, y, len, thick, c);
            Fill(x + t, y + h - thick, len, thick, c);
        }
        for (var t = 0f; t < h; t += dash + gap)
        {
            var len = MathF.Min(dash, h - t);
            Fill(x, y + t, thick, len, c);
            Fill(x + w - thick, y + t, thick, len, c);
        }
    }

    /// <summary>Text centred on a local point, with a soft shadow.</summary>
    public void Text(string text, Vector2 at, float size, Color c, bool shadow = true)
    {
        var px = Px(size);
        if (px < 4)
        {
            return;
        }
        var s = Map(at);
        var measured = R.MeasureText(text, px);
        var pos = s - measured / 2;
        if (shadow)
        {
            R.DrawText(text, pos + new Vector2(1, 1), new Color(0, 0, 0, 128), px);
        }
        R.DrawText(text, pos, Tint(c), px);
    }
}
