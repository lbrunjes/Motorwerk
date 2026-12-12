using System.Numerics;
using Motorwerk;

namespace Platformer;

/// <summary>
/// Draws a player: a rounded body in their colour with eyes looking the way they face, stick legs and arms that
/// walk, jump, climb, reach for levers and heave when throwing. It squashes on landing and stretches on jumping,
/// tumbles when thrown, and wears reading glasses when grown past 2x.
/// </summary>
public static class PlayerArt
{
    const float Leg = 9;

    public static void Draw(Pen world, Player p)
    {
        // Blinking after a respawn, faded once at the goal: mixed towards the sky rather than see-through.
        var fade = p.Finished ? 0.45f : p.Invuln > 0 && (int)MathF.Floor(p.Invuln * 12) % 2 == 0 ? 0.55f : 0;
        var sx = 1 + p.Squash * 0.6f;
        var sy = 1 - p.Squash;
        var k = p.Size;
        float bw = p.W / k, bh = p.H / k;
        var f = p.Facing;
        var top = -bh;
        var bodyBottom = -Leg + 1;
        var limb = Pen.Shade(p.Color, -0.4f);
        var arm = Pen.Shade(p.Color, -0.2f);
        var moving = p.Grounded && MathF.Abs(p.Vx) > 20;
        var swing = moving ? MathF.Sin(p.WalkPhase) : 0;

        // Local coordinates have the feet (bottom centre) at the origin, so squash and stretch scale from the
        // ground; a tumble turns about the middle of the body.
        var pen = world with
        {
            Origin = new(p.X + p.W / 2, p.Y + p.H),
            Scale = new(sx * k, sy * k),
            Rotation = p.Spin,
            Pivot = new(0, -p.H / 2),
            Fade = fade,
            FadeTo = Art.SkyMid,
        };

        // Legs: a walk cycle on the ground, tucked while rising, spread while falling.
        foreach (var (hx, side) in new[] { (-4f, 1), (4f, -1) })
        {
            var (dx, fy) = p.Climbing ? (0f, -2.5f - (1 + MathF.Sin(p.ClimbPhase) * side) * 2.5f)
                : p.Grounded ? (swing * 5 * side, -2.5f)
                : p.Vy < 0 ? (side > 0 ? 3f * f : -2f * f, side > 0 ? -5f : -3f)
                : (side * 2.5f, -2.5f);
            pen.Line(new(hx, -Leg), new(hx + dx, fy), 5, limb);
            pen.RoundRect(hx + dx - 3 + f * 1.5f, fy - 1.5f, 6, 4, 2, Color.Hex("#222222"));
        }

        var shoulderY = top + 12;
        // side: +1 is the front arm (the side we face), -1 the back one. The front arm reaches out on "use".
        (Vector2 From, Vector2 To) Arm(int side)
        {
            var x = side * f * (bw / 2 - 1);
            var from = new Vector2(x, shoulderY);
            Vector2 to = p.ThrowFlash > 0 ? new(x + f * 8, shoulderY - 10)
                : p.Climbing ? new(x * 0.7f, shoulderY - 9 + MathF.Sin(p.ClimbPhase) * side * 4)
                : side > 0 && p.UseFlash > 0 ? new(x + f * 9, shoulderY + 1)
                : !p.Grounded && p.Vy < 0 ? new(x + side * f * 4, shoulderY - 8)
                : !p.Grounded ? new(x + side * f * 6, shoulderY + 4)
                : new(x - swing * 4 * side + side * f, shoulderY + 8);
            return (from, to);
        }
        void DrawArm(int side)
        {
            var (from, to) = Arm(side);
            pen.Line(from, to, 4, arm);
            pen.Disc(to, 2.5f, Pen.Shade(p.Color, 0.25f));
        }

        DrawArm(-1);
        pen.RoundRect(-bw / 2, top, bw, bodyBottom - top, 6, p.Color);
        pen.Fill(-bw / 2 + 3, bodyBottom - 5, bw - 6, 2, new Color(0, 0, 0, 46));   // belt

        var ex = f * 4f;
        var ey = top + 8;
        pen.Fill(ex - 6, ey - 3, 5, 7, Color.White);
        pen.Fill(ex + 1, ey - 3, 5, 7, Color.White);
        pen.Fill(ex - 5 + f * 1.5f, ey - 1, 3, 4, Color.Hex("#111111"));
        pen.Fill(ex + 2 + f * 1.5f, ey - 1, 3, 4, Color.Hex("#111111"));
        if (p.Size > 2)
        {
            Glasses(pen, ex, ey, f, bw);
        }
        DrawArm(1);

        if (p.UseFlash > 0)
        {
            var t = 1 - p.UseFlash / 0.25f;
            world.Ring(new(p.X + p.W / 2, p.Y + p.H / 2), 14 + t * 18, 2, Pen.Alpha(Color.White, 1 - t));
        }
        // The name sits over the (squashed) head.
        var headTop = p.Y + p.H - p.H * sy;
        (world with { Fade = fade, FadeTo = Art.SkyMid }).Text(p.Label, new(p.X + p.W / 2, headTop - 10), 11, p.Color);
    }

    /// <summary>Big players need reading glasses: half-moon lenses perched low on the eyes, a bridge and an arm back to the ear.</summary>
    static void Glasses(Pen pen, float ex, float ey, int f, float bw)
    {
        var frame = Color.Hex("#2b1d0e");
        foreach (var lx in new[] { ex - 7, ex + 0.5f })
        {
            pen.RoundRect(lx, ey - 0.5f, 6.5f, 5, 2, new Color(210, 235, 255, 90));
            pen.Fill(lx, ey - 0.5f, 6.5f, 0.8f, frame);
            pen.Fill(lx, ey + 3.7f, 6.5f, 0.8f, frame);
            pen.Fill(lx, ey - 0.5f, 0.8f, 5, frame);
            pen.Fill(lx + 5.7f, ey - 0.5f, 0.8f, 5, frame);
            pen.Line(new(lx + 1.5f, ey + 0.8f), new(lx + 3, ey + 0.8f), 0.8f, new Color(255, 255, 255, 204), round: false);
        }
        pen.Line(new(ex - 0.5f, ey + 0.5f), new(ex + 0.5f, ey + 0.5f), 0.8f, frame, round: false);
        pen.Line(new(ex - f * 7, ey + 0.5f), new(-f * bw / 2, ey - 0.5f), 0.8f, frame, round: false);
    }
}
