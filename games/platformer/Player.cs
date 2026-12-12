using Motorwerk;

namespace Platformer;

/// <summary>A player: one device (a pad or a keyboard layout) controlling one body.</summary>
public sealed class Player : Body
{
    /// <summary>A normal-size player's body.</summary>
    public const float PW = 22, PH = 28;
    const float ThrowFlashTime = 0.3f, UseFlashTime = 0.25f;

    public Player(Match m, int slot, string deviceId, string deviceName) : base(m)
    {
        Slot = slot;
        DeviceId = deviceId;
        DeviceName = deviceName;
        Color = m.SavedColors.GetValueOrDefault(deviceId, Art.SlotColor(slot));
        Name = m.SavedNames.GetValueOrDefault(deviceId);
        if (ColorTaken(Color))
        {
            Color = Art.SlotColor(slot);
        }
        if (ColorTaken(Color))
        {
            CycleColor(1, effects: false);
        }
        W = PW;
        H = PH;
        Respawn();
    }

    public int Slot { get; }
    public string DeviceId { get; }
    public string DeviceName { get; }
    public Color Color { get; private set; }
    /// <summary>A single character chosen with rename; null shows "P&lt;slot&gt;".</summary>
    public string? Name { get; private set; }
    /// <summary>1 normally; grows up to GrowMax while four buttons are held, and shrinks back otherwise.</summary>
    public float Size { get; private set; } = 1;
    public int Facing { get; private set; } = 1;
    /// <summary>The last checkpoint tile touched: where we respawn.</summary>
    public (int X, int Y)? Checkpoint { get; set; }
    public bool Climbing { get; private set; }
    public float ClimbPhase { get; private set; }
    public float WalkPhase { get; private set; }
    public float Squash { get; private set; }
    /// <summary>Tumble angle while thrown.</summary>
    public float Spin { get; private set; }
    public float UseFlash { get; private set; }
    public float ThrowFlash { get; private set; }
    /// <summary>Blinking and safe from spikes for a moment after (re)spawning.</summary>
    public float Invuln { get; private set; }
    /// <summary>Reached a goal: faded, frozen, and passed through by everyone else.</summary>
    public bool Finished { get; set; }

    float coyote, jumpBuffer, throwCooldown, thrown;
    bool jumpCut;
    int spinDir = 1;

    public override bool ClimbingLadder => Climbing;

    /// <summary>Shown over the player, in the HUD and in the finish order.</summary>
    public string Label => Name ?? $"P{Slot + 1}";

    Tuning Tune => M.Tune;

    bool ColorTaken(Color c) => M.Players.Any(p => p is not null && p != this && p.Color == c);

    public void Respawn()
    {
        var (sx, sy) = Checkpoint is { } c ? Match.CheckpointSpot(c) : M.Spawns[Slot % M.Spawns.Count];
        // Spawn points are for normal-size players: keep big ones centred, feet on the floor.
        X = sx - (W - PW) / 2;
        Y = sy - (H - PH);
        ResetMotion();
        coyote = 0;
        jumpBuffer = 0;
        jumpCut = true;
        UseFlash = 0;
        ThrowFlash = 0;
        throwCooldown = 0;
        thrown = 0;
        Climbing = false;
        ClimbPhase = 0;
        Spin = 0;
        Invuln = 1;
        Finished = false;
        Squash = 0;
        WalkPhase = 0;
    }

    /// <summary>Back to normal size and the level's spawn (a new level loaded).</summary>
    public void Restart()
    {
        Checkpoint = null;
        Size = 1;
        W = PW;
        H = PH;
        Respawn();
    }

    /// <summary>Steps through the colour choices, skipping colours other players are wearing.</summary>
    public void CycleColor(int dir, bool effects = true)
    {
        var n = Art.ColorChoices.Length;
        var i = Math.Max(0, Array.IndexOf(Art.ColorChoices, Color));
        for (var k = 0; k < n; k++)
        {
            i = (i + dir + n) % n;
            if (!ColorTaken(Art.ColorChoices[i]))
            {
                break;
            }
        }
        Color = Art.ColorChoices[i];
        M.SavedColors[DeviceId] = Color;
        if (effects)
        {
            M.Burst(X + W / 2, Y + H / 2, Color, 10, 150, 0.4f);
        }
    }

    /// <summary>Changes size, keeping our feet where they are and staying centred, nudging sideways past a wall. False if there's no room.</summary>
    bool SetSize(float k)
    {
        var (w, h) = (PW * k, PH * k);
        var cx = X + W / 2;
        var bottom = Y + H;
        foreach (var shift in new[] { 0f, -(w - W), w - W })
        {
            var x = cx - w / 2 + shift;
            var y = bottom - h;
            if (M.RectHitsSolid(x, y, w, h))
            {
                continue;
            }
            Size = k;
            X = x;
            Y = y;
            W = w;
            H = h;
            return true;
        }
        return false;
    }

    /// <summary>Grows while four buttons are held, shrinks back otherwise; a soft tick (and a few sparks) every 10%.</summary>
    void ChangeSize(bool growing)
    {
        var target = growing ? Tune.GrowMax : 1;
        if (Size == target)
        {
            return;
        }
        var step = Tune.GrowRate * Match.Dt;
        var next = growing ? MathF.Min(target, Size + step) : MathF.Max(target, Size - step);
        var before = (int)MathF.Floor(Size * 10 + 1e-4f);
        if (!SetSize(next))
        {
            return;
        }
        if ((int)MathF.Floor(Size * 10 + 1e-4f) != before)
        {
            M.Sfx?.GrowTick(Size);
            M.Burst(X + W / 2, Y, Color, 4, 120, 0.4f);
        }
    }

    /// <summary>Renames to a random printable character (! to ~), never the same one twice in a row.</summary>
    void Rename()
    {
        string c;
        do
        {
            c = ((char)(33 + Random.Shared.Next(94))).ToString();
        }
        while (c == Name);
        Name = c;
        M.SavedNames[DeviceId] = c;
        M.Sfx?.Rename();
        M.Burst(X + W / 2, Y - 6, Color, 8, 140, 0.4f);
    }

    public override void Die()
    {
        M.Burst(X + W / 2, Y + H / 2, Color, 24, 320, 0.8f);
        Respawn();
    }

    public void Update(Controls? input)
    {
        if (input?.Hit("jump") == true)
        {
            jumpBuffer = Tune.JumpBuffer;
        }
        else
        {
            jumpBuffer -= Match.Dt;
        }
        ChangeSize(input is not null && input.Held >= 4);

        // Ladders: up grabs one we're touching, down climbs onto one we're standing on.
        var up = input?["up"] == true;
        var down = input?["down"] == true;
        if (!Climbing && (up && OnLadder() || down && Grounded && LadderBelow()))
        {
            StartClimb();
        }
        if (!(Climbing && Climb(input)))
        {
            Walk(input);
        }

        if (Y > M.Level.Height * Level.TileSize + Level.TileSize * 4 || TouchingSpikes())
        {
            Die();
            return;
        }
        if (M.Touching(this, Tile.Goal))
        {
            M.ReachGoal(this);
            return;
        }
        CheckCheckpoint();

        if (input is not null)
        {
            if (input.Hit("use"))
            {
                Use();
            }
            if (input.Hit("throw"))
            {
                ThrowNearby();
            }
            if (input.Hit("rename"))
            {
                Rename();
            }
            if (input.Hit("color_next"))
            {
                CycleColor(1);
            }
            if (input.Hit("color_prev"))
            {
                CycleColor(-1);
            }
        }
        UseFlash = MathF.Max(0, UseFlash - Match.Dt);
        ThrowFlash = MathF.Max(0, ThrowFlash - Match.Dt);
        throwCooldown = MathF.Max(0, throwCooldown - Match.Dt);
        Invuln = MathF.Max(0, Invuln - Match.Dt);
    }

    /// <summary>Normal movement: run, jump, fall.</summary>
    void Walk(Controls? input)
    {
        var inX = input?.X ?? 0;
        // Slower while pushing a crate.
        var target = inX * (Pushing ? Tune.PushSpeed : Tune.MaxSpeed);
        Pushing = false;
        var accel = Grounded ? (inX != 0 ? Tune.Accel : Tune.Friction) : Tune.AirAccel;
        if (thrown > 0)
        {
            accel = Tune.AirAccel * Tune.ThrowControl;   // keep the throw's momentum
        }
        Vx = Match.Approach(Vx, target, accel * Match.Dt);
        if (inX != 0)
        {
            Facing = Math.Sign(inX);
        }

        coyote = Grounded ? Tune.Coyote : coyote - Match.Dt;
        if (jumpBuffer > 0 && input?["down"] == true && Grounded && OnPlatform)
        {
            DropTimer = Tune.DropTime;
            jumpBuffer = 0;
            coyote = 0;
        }
        else if (jumpBuffer > 0 && coyote > 0)
        {
            Vy = -Tune.JumpVel;
            jumpBuffer = 0;
            coyote = 0;
            jumpCut = false;
            Squash = -0.25f;
            M.Burst(X + W / 2, Y + H, new Color(255, 255, 255, 179), 6, 120, 0.3f);
            M.Sfx?.Jump(Slot);
        }
        if (input?["jump"] != true && !jumpCut && Vy < 0)
        {
            Vy *= 0.5f;   // variable jump height
            jumpCut = true;
        }

        Vy = MathF.Min(Vy + Tune.Gravity * Match.Dt, Tune.MaxFall);
        DropTimer -= Match.Dt;

        var wasGrounded = Grounded;
        var fallSpeed = Vy;
        Move(Vx * Match.Dt, Vy * Match.Dt);
        if (Grounded && !wasGrounded)
        {
            Squash = 0.3f;
            if (fallSpeed > 200)
            {
                M.Sfx?.Land(Slot, fallSpeed);   // not for tiny drops (stairs, bumps)
            }
        }
        if (Grounded)
        {
            // Footsteps land each time the walk cycle's legs cross (every half turn).
            var before = (int)MathF.Floor(WalkPhase / MathF.PI);
            WalkPhase += MathF.Abs(Vx) * Match.Dt * 0.07f;
            var steps = (int)MathF.Floor(WalkPhase / MathF.PI);
            if (steps != before && MathF.Abs(Vx) > 20)
            {
                M.Sfx?.Step(Slot, steps % 2 == 1);
            }
        }
        Squash *= 0.8f;
        if (thrown > 0)
        {
            thrown = Grounded ? 0 : thrown - Match.Dt;
            Spin = thrown > 0 ? Spin + spinDir * Match.Dt * 14 : 0;
        }
    }

    /// <summary>Is a ladder under our middle, anywhere from head to feet?</summary>
    bool OnLadder() => M.ForTilesIn(X + W / 2 - 1, Y, 2, H, (t, _, _) => t == Tile.Ladder);

    /// <summary>Are we standing on the top of a ladder?</summary>
    bool LadderBelow() => M.TileAt((int)MathF.Floor((X + W / 2) / Level.TileSize), (int)MathF.Floor((Y + H + 1) / Level.TileSize)) == Tile.Ladder;

    void StartClimb()
    {
        Climbing = true;
        Vx = 0;
        Vy = 0;
        thrown = 0;
        Spin = 0;
        jumpBuffer = 0;
    }

    /// <summary>Climbing: no gravity; up and down climb, left and right shuffle. False if we let go this frame (then we walk, e.g. jump off).</summary>
    bool Climb(Controls? input)
    {
        var up = input?["up"] == true;
        var down = input?["down"] == true;
        var inX = input?.X ?? 0;
        // Jump off with jump alone (on the keyboards jump and up share a key: that climbs).
        if (input?.Hit("jump") == true && !up)
        {
            Climbing = false;
            coyote = Tune.Coyote;
            jumpBuffer = Tune.JumpBuffer;
            return false;
        }
        jumpBuffer = 0;
        Vx = inX * Tune.ClimbSide;
        Vy = ((down ? 1 : 0) - (up ? 1 : 0)) * Tune.ClimbSpeed;
        if (inX != 0)
        {
            Facing = Math.Sign(inX);
        }
        var oldY = Y;
        Move(Vx * Match.Dt, Vy * Match.Dt);

        // Rung clanks, like footsteps.
        var before = (int)MathF.Floor(ClimbPhase / MathF.PI);
        ClimbPhase += MathF.Abs(Y - oldY) * 0.12f;
        var steps = (int)MathF.Floor(ClimbPhase / MathF.PI);
        if (steps != before)
        {
            M.Sfx?.Step(Slot, steps % 2 == 1);
        }

        if (!OnLadder())
        {
            Climbing = false;   // climbed off the top or shuffled off the side
            Vy = 0;
        }
        else if (Grounded && !up)
        {
            Climbing = false;   // reached the bottom
        }
        return true;
    }

    void CheckCheckpoint() => M.ForTilesIn(X, Y, W, H, (t, tx, ty) =>
    {
        if (t != Tile.Checkpoint)
        {
            return false;
        }
        if (Checkpoint != (tx, ty))
        {
            Checkpoint = (tx, ty);
            M.Sfx?.Checkpoint(Slot);
            var (sx, sy) = Match.CheckpointSpot((tx, ty));
            M.Burst(sx + W / 2, sy, Color, 14, 220, 0.6f);
        }
        return true;
    });

    bool TouchingSpikes() => Invuln <= 0 && M.ForTilesIn(X, Y, W, H, (t, tx, ty) =>
    {
        if (t != Tile.Spike)
        {
            return false;
        }
        var sx = tx * Level.TileSize + 4f;
        var sy = ty * Level.TileSize + Level.TileSize * 0.5f;
        return X < sx + Level.TileSize - 8 && X + W > sx && Y + H > sy;
    });

    /// <summary>Flips the switch if a lever is within reach.</summary>
    void Use()
    {
        UseFlash = UseFlashTime;
        const float pad = 6;
        M.ForTilesIn(X - pad, Y - pad, W + pad * 2, H + pad * 2, (t, _, _) =>
        {
            if (t != Tile.Lever)
            {
                return false;
            }
            M.FlipSwitch();
            M.Sfx?.Lever(M.SwitchOn);
            M.Burst(X + W / 2, Y, Color.Hex(M.SwitchOn ? "#e74c3c" : "#3498db"), 14, 200, 0.5f);
            return true;
        });
    }

    /// <summary>Flings the nearest player in reach away from us (preferring whoever is in front). With nobody in reach it's just a swing.</summary>
    void ThrowNearby()
    {
        if (throwCooldown > 0)
        {
            return;
        }
        throwCooldown = Tune.ThrowCooldown;
        ThrowFlash = ThrowFlashTime;
        var cx = X + W / 2;
        var cy = Y + H / 2;
        Player? target = null;
        var best = float.PositiveInfinity;
        foreach (var q in M.Players)
        {
            if (!Match.InPlay(q) || q == this)
            {
                continue;
            }
            var dx = q!.X + q.W / 2 - cx;
            var dy = q.Y + q.H / 2 - cy;
            if (MathF.Abs(dx) > (W + q.W) / 2 + Tune.ThrowReachX || MathF.Abs(dy) > (H + q.H) / 2 + Tune.ThrowReachY)
            {
                continue;
            }
            var score = MathF.Sqrt(dx * dx + dy * dy) - (Math.Sign(dx) == Facing ? 12 : 0);
            if (score < best)
            {
                best = score;
                target = q;
            }
        }
        if (target is null)
        {
            M.Sfx?.Swing();
            return;
        }
        // Throw away from us so we don't block the throw; up and forward if they're right on top of us.
        var away = target.X + target.W / 2 - cx;
        var dir = MathF.Abs(away) > 6 ? Math.Sign(away) : Facing;
        Facing = dir;
        target.Thrown(dir * Tune.ThrowVx + Vx * 0.3f, -Tune.ThrowVy, dir);
        M.Sfx?.Throw(Slot, target.Slot);
        M.Burst(target.X + target.W / 2, target.Y + target.H, new Color(255, 255, 255, 204), 10, 180, 0.35f);
    }

    /// <summary>Sent flying by another player: little air control for a moment, tumbling.</summary>
    void Thrown(float vx, float vy, int dir)
    {
        Vx = vx;
        Vy = vy;
        thrown = Tune.ThrowTime;
        Climbing = false;
        spinDir = dir;
        jumpCut = true;       // letting go of jump doesn't cut the throw short
        jumpBuffer = 0;
        coyote = 0;
        Grounded = false;
        StandingOn = null;
    }
}
