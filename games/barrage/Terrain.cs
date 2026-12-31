using System.Numerics;
using Motorwerk;

namespace Barrage;

/// <summary>
/// The ground as a height map: for each column a few pixels wide, the y of its surface. Everything below the
/// surface is solid. Blasts dig earth out of a column and the earth above falls in, so there are never caves.
/// </summary>
public sealed class Terrain
{
    public const int ColumnWidth = 2;
    public const float Bottom = 720;

    public float[] Top { get; private set; } = [];
    public Color Dirt { get; private set; } = Color.Hex("#6b4a2b");
    public Color Grass { get; private set; } = Color.Hex("#4caf50");

    static readonly (string Dirt, string Grass)[] Palettes =
        [("#6b4a2b", "#4caf50"), ("#8a7a5a", "#d8c890"), ("#4a4f5c", "#e8f0ff"), ("#5a2e2e", "#ff8a3c")];

    public static Terrain Generate(int seed, float width)
    {
        var noise = new Noise(seed);
        var random = new Random(seed);
        var palette = Palettes[random.Next(Palettes.Length)];
        var baseline = 430 + random.NextSingle() * 80;
        var hills = 120 + random.NextSingle() * 90;
        var columns = (int)(width / ColumnWidth);
        return new Terrain
        {
            Top = [.. Enumerable.Range(0, columns).Select(c =>
                Math.Clamp(baseline - noise.Fractal(c * ColumnWidth / 380f, 0.5f, 4) * hills, 180, 680))],
            Dirt = Color.Hex(palette.Dirt),
            Grass = Color.Hex(palette.Grass),
        };
    }

    /// <summary>The surface height under an x position (off the edges counts as the bottom of the screen).</summary>
    public float HeightAt(float x)
    {
        var c = (int)(x / ColumnWidth);
        return c >= 0 && c < Top.Length ? Top[c] : Bottom;
    }

    public bool Solid(Vector2 p) => p.Y >= HeightAt(p.X);

    /// <summary>Levels the ground around x to its average height, so a tank starts on a flat pad.</summary>
    public void Flatten(float x, float halfWidth)
    {
        var from = Math.Max(0, (int)((x - halfWidth) / ColumnWidth));
        var to = Math.Min(Top.Length - 1, (int)((x + halfWidth) / ColumnWidth));
        var level = Top[from..(to + 1)].Average();
        for (var c = from; c <= to; c++)
        {
            Top[c] = level;
        }
    }

    /// <summary>
    /// Applies a round blast: digging removes the part of the circle that's inside each column's earth (the earth
    /// above slides down to fill it); dirt adds the circle's height to each column instead.
    /// </summary>
    public void Blast(Vector2 centre, float radius, bool dirt)
    {
        var from = Math.Max(0, (int)((centre.X - radius) / ColumnWidth));
        var to = Math.Min(Top.Length - 1, (int)((centre.X + radius) / ColumnWidth));
        for (var c = from; c <= to; c++)
        {
            var dx = c * ColumnWidth + ColumnWidth / 2f - centre.X;
            if (MathF.Abs(dx) >= radius)
            {
                continue;
            }
            var dy = MathF.Sqrt(radius * radius - dx * dx);
            if (dirt)
            {
                Top[c] = Math.Max(40, Top[c] - dy * 2);
                continue;
            }
            var removed = Math.Max(0, Math.Min(centre.Y + dy, Bottom) - Math.Max(centre.Y - dy, Top[c]));
            Top[c] = Math.Min(Bottom, Top[c] + removed);
        }
    }

    /// <summary>
    /// The barrel as a windscreen wiper: clears the earth in the wedge of a circle (centre <paramref name="pivot"/>,
    /// radius <paramref name="reach"/>) that the barrel swept through turning from one angle to the other (degrees,
    /// 0 = right, 90 = up). As with digging, the earth above slides down into the gap, so sweeping back and forth wears
    /// a pile away. Returns whether any earth was cleared.
    /// </summary>
    public bool Sweep(Vector2 pivot, float reach, float fromAngle, float toAngle)
    {
        const float barrelHalfWidth = 2;
        // the wedge is never more than half a circle, so it's convex: in each column it covers one stretch of y
        var spans = new Dictionary<int, (float Top, float Bottom)>();
        var low = Math.Min(fromAngle, toAngle);
        var high = Math.Max(fromAngle, toAngle);
        var steps = Math.Max(1, (int)MathF.Ceiling((high - low) / 2));
        for (var i = 0; i <= steps; i++)
        {
            var radians = (low + (high - low) * i / steps) * MathF.PI / 180;
            var dir = new Vector2(MathF.Cos(radians), -MathF.Sin(radians));
            for (var d = 0f; d <= reach; d++)
            {
                var p = pivot + dir * d;
                var c = (int)MathF.Floor(p.X / ColumnWidth);
                if (c < 0 || c >= Top.Length)
                {
                    continue;
                }
                spans[c] = spans.TryGetValue(c, out var s)
                    ? (Math.Min(s.Top, p.Y - barrelHalfWidth), Math.Max(s.Bottom, p.Y + barrelHalfWidth))
                    : (p.Y - barrelHalfWidth, p.Y + barrelHalfWidth);
            }
        }
        var cleared = false;
        foreach (var (c, span) in spans)
        {
            var removed = Math.Max(0, Math.Min(span.Bottom, Bottom) - Math.Max(span.Top, Top[c]));
            if (removed > 0)
            {
                Top[c] = Math.Min(Bottom, Top[c] + removed);
                cleared = true;
            }
        }
        return cleared;
    }

    public void Draw(IRenderer r)
    {
        for (var c = 0; c < Top.Length; c++)
        {
            var top = Top[c];
            if (top >= Bottom)
            {
                continue;
            }
            r.FillRect(new RectF(new(c * ColumnWidth, top), new(ColumnWidth, Bottom - top)), Dirt);
            r.FillRect(new RectF(new(c * ColumnWidth, top), new(ColumnWidth, Math.Min(5, Bottom - top))), Grass);
        }
    }
}

/// <summary>Projectile flight, shared by real shells and the CPU's practice shots.</summary>
public static class Ballistics
{
    /// <summary>The launch velocity for an angle (degrees, 0 = right, 90 = straight up) and power (0-1000).</summary>
    public static Vector2 Launch(float angle, float power, Tuning tune)
    {
        var radians = angle * MathF.PI / 180;
        return new Vector2(MathF.Cos(radians), -MathF.Sin(radians)) * power * tune.PowerScale;
    }

    /// <summary>
    /// One step of flight. Gravity pulls down at a constant rate. The air drags the shell's sideways speed towards the
    /// wind's speed, quickly at first and then more gently as it gets close (an exponential approach). So sideways speed
    /// levels off while falling speed keeps building, and the path keeps curving downwards instead of straightening
    /// into a slanted line as it would if the wind just pushed harder and harder.
    /// </summary>
    public static Vector2 Step(Vector2 velocity, float wind, float dt, Tuning tune) => new(
        velocity.X + (wind - velocity.X) * (1 - MathF.Exp(-tune.WindDrag * dt)),
        velocity.Y + tune.Gravity * dt);

    /// <summary>Applies the level's side edges to a shell that has just moved: wrap it round or bounce it back in.</summary>
    public static (Vector2 Pos, Vector2 Vel) Edges(Vector2 pos, Vector2 vel, EdgeMode mode, float width, Tuning tune)
    {
        if (mode == EdgeMode.Wrap)
        {
            return (pos with { X = (pos.X % width + width) % width }, vel);
        }
        if (mode == EdgeMode.Rubber && pos.X < 0)
        {
            return (pos with { X = -pos.X }, vel with { X = MathF.Abs(vel.X) * tune.WallBounce });
        }
        if (mode == EdgeMode.Rubber && pos.X > width)
        {
            return (pos with { X = width * 2 - pos.X }, vel with { X = -MathF.Abs(vel.X) * tune.WallBounce });
        }
        return (pos, vel);
    }

    /// <summary>
    /// Where a shot would land, ignoring tanks; null if it leaves the screen sideways or (at the ghost power, which
    /// passes through the ground) never hits anything.
    /// </summary>
    public static Vector2? Predict(Vector2 from, float angle, float power, float wind, Terrain terrain, Tuning tune, float width, EdgeMode edges)
    {
        if (MathF.Round(power) == tune.GhostPower)
        {
            return null;
        }
        const float dt = 1 / 60f;
        var p = from;
        var v = Launch(angle, power, tune);
        for (var i = 0; i < 60 * 15; i++)
        {
            v = Step(v, wind, dt, tune);
            (p, v) = Edges(p + v * dt, v, edges, width, tune);
            if (p.X < -50 || p.X > width + 50)
            {
                return null;
            }
            if (terrain.Solid(p))
            {
                return p;
            }
        }
        return null;
    }
}
