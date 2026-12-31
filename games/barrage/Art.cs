using System.Numerics;
using Motorwerk;

namespace Barrage;

/// <summary>Drawing shared by the title screen and the game.</summary>
static class Art
{
    /// <summary>
    /// A tank whose treads sit on <paramref name="pos"/>, barrel at <paramref name="angle"/> degrees (0 = right, 90 = up).
    /// Every style keeps the barrel's pivot and length, so <see cref="Muzzle"/> is the same for all of them.
    /// </summary>
    public static void DrawTank(IRenderer r, Vector2 pos, float angle, Color color, TankStyle style = TankStyle.Classic, float scale = 1)
    {
        var radians = angle * MathF.PI / 180;
        var dir = new Vector2(MathF.Cos(radians), -MathF.Sin(radians));
        var turret = pos + new Vector2(0, -14) * scale;
        var dark = Color.Hex("#2a2a2a");
        var steel = Color.Hex("#d0d0d0");
        var shade = new Color((byte)(color.R * 0.7f), (byte)(color.G * 0.7f), (byte)(color.B * 0.7f), color.A);

        // the barrel first, so the turret covers its root
        var thickness = style switch
        {
            TankStyle.Heavy => 6f,
            TankStyle.Scout => 3f,
            TankStyle.Artillery => 5f,
            _ => 4f,
        };
        for (var d = 6; d <= 22; d += 2)
        {
            r.FillRect(new RectF(turret + dir * d * scale - new Vector2(thickness / 2 * scale), new(thickness * scale, thickness * scale)), steel);
        }
        if (style == TankStyle.Artillery)
        {
            r.FillRect(new RectF(turret + dir * 21 * scale - new Vector2(3.5f * scale), new(7 * scale, 7 * scale)), steel);
        }

        switch (style)
        {
            case TankStyle.Heavy:
                r.FillRect(Part(pos, -10, -19, 20, 9, scale), color);
                r.FillRect(Part(pos, -17, -11, 34, 7, scale), color);
                r.FillRect(Part(pos, -17, -11, 34, 2, scale), shade);
                r.FillRect(Part(pos, -18, -6, 36, 6, scale), dark);
                for (var x = -14; x <= 10; x += 8)
                {
                    r.FillRect(Part(pos, x, -4, 4, 2, scale), Color.Hex("#555555"));
                }
                break;
            case TankStyle.Scout:
                r.FillRect(Part(pos, -6, -17, 12, 6, scale), color);
                r.FillRect(Part(pos, -13, -11, 26, 6, scale), color);
                r.FillRect(Part(pos, 9, -11, 4, 3, scale), shade);
                r.FillRect(Part(pos, -12, -5, 24, 5, scale), dark);
                break;
            case TankStyle.Dome:
                Disc(r, turret, 8 * scale, color);
                r.FillRect(Part(pos, -15, -11, 30, 8, scale), color);
                r.FillRect(Part(pos, -12, -3, 24, 3, scale), shade);
                r.FillRect(Part(pos, -16, -5, 4, 5, scale), dark);
                r.FillRect(Part(pos, 12, -5, 4, 5, scale), dark);
                r.FillRect(Part(pos, -14, -2, 28, 2, scale), dark);
                break;
            case TankStyle.Artillery:
                r.FillRect(Part(pos, -7, -20, 14, 10, scale), color);
                r.FillRect(Part(pos, -7, -20, 14, 2, scale), shade);
                r.FillRect(Part(pos, -15, -11, 30, 6, scale), color);
                r.FillRect(Part(pos, -16, -5, 32, 5, scale), dark);
                break;
            default:
                r.FillRect(Part(pos, -8, -18, 16, 8, scale), color);
                r.FillRect(Part(pos, -15, -11, 30, 8, scale), color);
                r.FillRect(Part(pos, -16, -5, 32, 5, scale), dark);
                break;
        }
    }

    /// <summary>An open parachute above a tank whose treads sit on <paramref name="pos"/>: a striped canopy on four cords.</summary>
    public static void DrawParachute(IRenderer r, Vector2 pos, Color color)
    {
        var top = pos + new Vector2(0, -100); // above the name, health bar and turn marker
        const float radius = 26;
        // the canopy: the top half of a disc, in stripes of the tank's colour and white
        for (var dy = -radius; dy < 0; dy += 2)
        {
            var half = MathF.Sqrt(radius * radius - dy * dy);
            for (var x = -half; x < half; x += 6)
            {
                var stripe = ((int)((x + radius) / 6) % 2 == 0) ? color : Color.White;
                r.FillRect(new RectF(top.X + x, top.Y + dy + radius / 2, Math.Min(6, half - x), 2), stripe);
            }
        }
        // the cords run from the canopy's rim down to the turret
        var hook = pos + new Vector2(0, -16);
        foreach (var rim in new[] { -radius, -radius / 3, radius / 3, radius })
        {
            var from = top + new Vector2(rim, radius / 2);
            for (var t = 0f; t <= 1; t += 0.08f)
            {
                r.FillRect(new RectF(Vector2.Lerp(from, hook, t), new(1.5f, 1.5f)), Color.Hex("#e0e0e0"));
            }
        }
    }

    /// <summary>Where the barrel's tip is, for launching shells.</summary>
    public static Vector2 Muzzle(Vector2 pos, float angle, float scale = 1)
    {
        var radians = angle * MathF.PI / 180;
        return pos + (new Vector2(0, -14) + new Vector2(MathF.Cos(radians), -MathF.Sin(radians)) * 22) * scale;
    }

    static RectF Part(Vector2 pos, float x, float y, float w, float h, float scale) =>
        new(pos.X + x * scale, pos.Y + y * scale, w * scale, h * scale);

    /// <summary>A filled circle, drawn as thin horizontal strips.</summary>
    public static void Disc(IRenderer r, Vector2 centre, float radius, Color color)
    {
        for (var dy = -radius; dy < radius; dy += 3)
        {
            var half = MathF.Sqrt(Math.Max(0, radius * radius - dy * dy));
            r.FillRect(new RectF(centre.X - half, centre.Y + dy, half * 2, 3), color);
        }
    }
}
