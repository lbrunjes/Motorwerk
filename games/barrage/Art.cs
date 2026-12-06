using System.Numerics;
using Motorwerk;

namespace Barrage;

/// <summary>Drawing shared by the title screen and the game.</summary>
static class Art
{
    /// <summary>A tank whose treads sit on <paramref name="pos"/>, barrel at <paramref name="angle"/> degrees (0 = right, 90 = up).</summary>
    public static void DrawTank(IRenderer r, Vector2 pos, float angle, Color color, float scale = 1)
    {
        var radians = angle * MathF.PI / 180;
        var dir = new Vector2(MathF.Cos(radians), -MathF.Sin(radians));
        var turret = pos + new Vector2(0, -14) * scale;
        for (var d = 6; d <= 22; d += 3)
        {
            r.FillRect(new RectF(turret + dir * d * scale - new Vector2(2 * scale), new(4 * scale, 4 * scale)), Color.Hex("#d0d0d0"));
        }
        r.FillRect(Part(pos, -8, -18, 16, 8, scale), color);
        r.FillRect(Part(pos, -15, -11, 30, 8, scale), color);
        r.FillRect(Part(pos, -16, -5, 32, 5, scale), Color.Hex("#2a2a2a"));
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
