using Motorwerk;

namespace Platformer;

/// <summary>Numbers worth tweaking, read from "tuning" in config.json (or the player's settings file). Speeds are px/s.</summary>
public sealed record Tuning(
    float MaxSpeed = 260,
    float Accel = 2200,
    float Friction = 2400,
    float AirAccel = 1500,
    float Gravity = 1800,
    float JumpVel = 640,
    float MaxFall = 900,
    float Coyote = 0.1f,
    float JumpBuffer = 0.12f,
    float DropTime = 0.25f,
    float PushSpeed = 150,
    float ElevatorSpeed = 96,
    float ElevatorWait = 1,
    float ClimbSpeed = 150,
    float ClimbSide = 90,
    float GrowRate = 0.1f,
    float GrowMax = 3,
    float ThrowReachX = 22,
    float ThrowReachY = 12,
    float ThrowVx = 420,
    float ThrowVy = 760,
    float ThrowTime = 0.9f,
    float ThrowControl = 0.15f,
    float ThrowCooldown = 0.35f,
    float FinishTime = 4);

/// <summary>Anything a body can stand on and be carried by: an elevator, a crate or a player.</summary>
public interface ISupport
{
    float X { get; }
    float Y { get; }
    float PrevX { get; }
    float PrevY { get; }
}

/// <summary>
/// A moving platform: a row of elevator tiles moving up and down, or a row of mover tiles sliding sideways.
/// It travels between Min and Max (of Y, or of X when Horizontal), pausing at each end.
/// </summary>
public sealed class Elevator : ISupport
{
    public bool Horizontal { get; init; }
    public float X { get; set; }
    public float Y { get; set; }
    public float W { get; init; }
    public float H { get; init; } = Art.ElevatorHeight;
    public float Min { get; init; }
    public float Max { get; init; }
    public int Dir { get; set; }
    public float Wait { get; set; }
    public float PrevX { get; set; }
    public float PrevY { get; set; }

    public float Pos
    {
        get => Horizontal ? X : Y;
        set
        {
            if (Horizontal)
            {
                X = value;
            }
            else
            {
                Y = value;
            }
        }
    }
}

public sealed class Particle
{
    public float X, Y, Vx, Vy, Life, Max, Size;
    public Color Color;
}

/// <summary>
/// Movement and collision shared by players and crates. Bodies are solid to each other; they stand on tiles,
/// platforms, stairs, elevators and each other, and get carried by whatever they stand on.
/// </summary>
public abstract class Body(Match m) : ISupport
{
    public const float Eps = 0.001f;
    /// <summary>Bodies walk up ledges this high (how stairs meet the ground; crates need 15).</summary>
    const float StepUp = 16;
    /// <summary>How far below a stair surface a falling body is lifted onto it.</summary>
    const float SlopeSnap = 16;
    const int T = Level.TileSize;

    protected Match M { get; } = m;
    public float X { get; set; }
    public float Y { get; set; }
    public float W { get; set; }
    public float H { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float PrevX { get; set; }
    public float PrevY { get; set; }
    public bool Grounded { get; set; }
    /// <summary>Standing on something we can drop through.</summary>
    public bool OnPlatform { get; set; }
    /// <summary>The body or elevator under us.</summary>
    public ISupport? StandingOn { get; set; }
    public float DropTimer { get; set; }
    public bool Pushing { get; set; }
    public bool Pushed { get; set; }

    public virtual bool Pushable => false;
    public virtual bool ClimbingLadder => false;

    public abstract void Die();

    protected void ResetMotion()
    {
        Vx = 0;
        Vy = 0;
        PrevX = X;
        PrevY = Y;
        Grounded = false;
        OnPlatform = false;
        StandingOn = null;
        DropTimer = 0;
        Pushing = false;
    }

    /// <summary>Moves by what we stand on (it has already moved: bodies update bottom-up, after elevators), then our own motion.</summary>
    protected void Move(float dx, float dy)
    {
        var s = StandingOn;
        var (cx, cy) = M.IsSupport(s) ? (s!.X - s.PrevX, s.Y - s.PrevY) : (0f, 0f);
        var wasGrounded = Grounded;
        MoveX(dx + cx);
        if (cy != 0)
        {
            MoveY(cy);
        }
        MoveY(dy);
        SettleOnStairs(wasGrounded);
    }

    /// <summary>Walks up small ledges (where stairs meet ground) instead of stopping.</summary>
    bool TryStep(int tx)
    {
        if (!Grounded)
        {
            return false;
        }
        for (var k = 1; k <= StepUp; k++)
        {
            if (!M.ColHitsSolid(tx, Y - k, H) && !M.RectHitsSolid(X, Y - k, W, H))
            {
                Y -= k;
                return true;
            }
        }
        return false;
    }

    /// <summary>Returns how far we actually moved. Pushes crates in the way, which push crates in theirs, up to a few deep.</summary>
    public float MoveX(float dx, int depth = 0)
    {
        if (dx == 0)
        {
            return 0;
        }
        var oldX = X;
        X += dx;
        if (dx > 0)
        {
            var tx = (int)MathF.Floor((X + W - Eps) / T);
            if (M.ColHitsSolid(tx, Y, H) && !TryStep(tx))
            {
                X = tx * T - W;
                Vx = 0;
            }
        }
        else
        {
            var tx = (int)MathF.Floor(X / T);
            if (M.ColHitsSolid(tx, Y, H) && !TryStep(tx))
            {
                X = (tx + 1) * T;
                Vx = 0;
            }
        }
        // Bodies block from the side, but only ones we weren't already overlapping, so overlapping bodies can separate.
        foreach (var q in M.Bodies())
        {
            if (q == this || !Match.OverlapsY(this, q))
            {
                continue;
            }
            if (dx > 0 && oldX + W <= q.X + Eps && X + W > q.X)
            {
                if (q.Pushable && depth < 4)
                {
                    q.MoveX(X + W - q.X, depth + 1);
                    q.Pushed = true;
                    Pushing = true;
                }
                if (X + W > q.X)
                {
                    X = q.X - W;
                    Vx = 0;
                }
            }
            else if (dx < 0 && oldX >= q.X + q.W - Eps && X < q.X + q.W)
            {
                if (q.Pushable && depth < 4)
                {
                    q.MoveX(X - (q.X + q.W), depth + 1);
                    q.Pushed = true;
                    Pushing = true;
                }
                if (X < q.X + q.W)
                {
                    X = q.X + q.W;
                    Vx = 0;
                }
            }
        }
        return X - oldX;
    }

    public void MoveY(float dy, int depth = 0)
    {
        var prevBottom = Y + H;
        var prevTop = Y;
        Y += dy;
        Grounded = false;
        OnPlatform = false;
        StandingOn = null;
        var x0 = (int)MathF.Floor(X / T);
        var x1 = (int)MathF.Floor((X + W - Eps) / T);
        if (dy > 0)
        {
            var landY = float.PositiveInfinity;
            var platform = false;
            ISupport? on = null;
            var ty = (int)MathF.Floor((Y + H - Eps) / T);
            for (var tx = x0; tx <= x1; tx++)
            {
                var tile = M.TileAt(tx, ty);
                if (M.SolidAt(tx, ty))
                {
                    landY = MathF.Min(landY, ty * T);
                    platform = false;
                }
                // One-way platforms, and the top of a ladder (except while climbing it).
                else if (DropTimer <= 0 && prevBottom <= ty * T + Eps &&
                    (tile == Tile.Platform || tile == Tile.Ladder && M.TileAt(tx, ty - 1) != Tile.Ladder && !ClimbingLadder) &&
                    ty * T < landY)
                {
                    landY = ty * T;
                    platform = true;
                }
            }
            // Elevators are one-way platforms that move. Compare with where the top was before this frame too,
            // so a rising elevator still catches us.
            if (DropTimer <= 0)
            {
                foreach (var e in M.Elevators)
                {
                    if (X + W <= e.X || X >= e.X + e.W)
                    {
                        continue;
                    }
                    if (prevBottom <= MathF.Max(e.Y, e.PrevY) + Eps && Y + H >= e.Y && e.Y < landY)
                    {
                        landY = e.Y;
                        on = e;
                        platform = true;
                    }
                }
            }
            // Bodies can stand on each other.
            foreach (var q in M.Bodies())
            {
                if (q == this || X + W <= q.X || X >= q.X + q.W)
                {
                    continue;
                }
                if (prevBottom <= MathF.Max(q.Y, q.PrevY) + Eps && Y + H >= q.Y && q.Y < landY)
                {
                    landY = q.Y;
                    on = q;
                    platform = false;
                }
            }
            if (!float.IsPositiveInfinity(landY))
            {
                Y = landY - H;
                Vy = 0;
                Grounded = true;
                OnPlatform = platform;
                StandingOn = on;
            }
        }
        else if (dy < 0)
        {
            var ty = (int)MathF.Floor(Y / T);
            for (var tx = x0; tx <= x1; tx++)
            {
                if (M.SolidAt(tx, ty))
                {
                    Y = (ty + 1) * T;
                    Vy = 0;
                    break;
                }
            }
            // Bump into bodies above. Crates get lifted (and keep rising with us).
            foreach (var q in M.Bodies())
            {
                if (q == this || !Match.OverlapsX(this, q))
                {
                    continue;
                }
                if (prevTop >= MathF.Min(q.Y, q.PrevY) + q.H - Eps && Y < q.Y + q.H)
                {
                    if (q.Pushable && depth < 4)
                    {
                        q.MoveY(Y - (q.Y + q.H), depth + 1);
                        q.Vy = MathF.Min(q.Vy, Vy);
                    }
                    if (Y < q.Y + q.H)
                    {
                        Y = q.Y + q.H;
                        Vy = 0;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Stairs: stand on the ramp under our middle. Lift onto it when we've sunk in a little, and follow it down
    /// while walking (instead of hopping off).
    /// </summary>
    void SettleOnStairs(bool wasGrounded)
    {
        if (Vy < 0)
        {
            return;
        }
        var cx = X + W / 2;
        var tx = (int)MathF.Floor(cx / T);
        var bottom = Y + H;
        var snapDown = wasGrounded && !Grounded ? 8 : 0;
        var r0 = (int)MathF.Floor((bottom - SlopeSnap) / T);
        var r1 = (int)MathF.Floor((bottom + snapDown) / T);
        for (var ty = r0; ty <= r1; ty++)
        {
            if (M.SlopeSurface(tx, ty, cx) is not { } s || bottom > s + SlopeSnap || bottom < s - snapDown)
            {
                continue;
            }
            if (Grounded && s > bottom || M.RectHitsSolid(X, s - H, W, H))
            {
                continue;
            }
            // Rising up stairs into a crate scoops it onto our head; other bodies stop us.
            // (Bodies already riding us get carried along when they update.)
            var newTop = s - H;
            var above = M.Bodies().Where(q => q != this && q.StandingOn != this && Match.OverlapsX(this, q) && q.Y < Y && q.Y + q.H > newTop + Eps).ToList();
            foreach (var q in above.Where(q => q.Pushable))
            {
                q.MoveY(newTop - (q.Y + q.H), 1);
            }
            if (above.Any(q => q.Y + q.H > newTop + Eps))
            {
                continue;
            }
            Y = newTop;
            Vy = 0;
            Grounded = true;
            OnPlatform = false;
            StandingOn = null;
            return;
        }
    }
}

/// <summary>A pushable crate: falls, can be stood on and stacked, rides elevators, and can be thrown up from below.</summary>
public sealed class Crate : Body
{
    readonly float homeX, homeY;

    public Crate(Match m, int tx, int ty) : base(m)
    {
        W = Art.CrateSize;
        H = Art.CrateSize;
        homeX = tx * Level.TileSize + (Level.TileSize - Art.CrateSize) / 2f;
        homeY = (ty + 1) * Level.TileSize - Art.CrateSize;
        Reset();
    }

    public override bool Pushable => true;

    /// <summary>Frames left of the scrape sound, so it doesn't stutter between pushes.</summary>
    public int ScrapeHold { get; set; }

    void Reset()
    {
        X = homeX;
        Y = homeY;
        ResetMotion();
    }

    /// <summary>Crates that fall out of the level or get crushed go back to where they started.</summary>
    public override void Die()
    {
        M.Burst(X + W / 2, Y + H / 2, Color.Hex("#c8893f"), 16, 220, 0.6f);
        Reset();
    }

    public void Update()
    {
        Vy = MathF.Min(Vy + M.Tune.Gravity * Match.Dt, M.Tune.MaxFall);
        var fallSpeed = Vy;
        var wasGrounded = Grounded;
        Move(0, Vy * Match.Dt);
        if (Grounded && !wasGrounded && fallSpeed > 250)
        {
            M.Sfx?.CrateLand(fallSpeed);
        }
        if (Y > M.Level.Height * Level.TileSize + Level.TileSize * 4)
        {
            Die();
        }
    }
}
