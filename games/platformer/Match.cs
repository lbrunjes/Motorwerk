using System.Numerics;
using Motorwerk;

namespace Platformer;

/// <summary>Who reached a goal, in order, for the finish screen.</summary>
public sealed record Finisher(int Slot, Color Color, string Label);

/// <summary>
/// One level being played: the tiles, moving platforms, crates, players, particles and camera. Steps at a fixed
/// 60 per second. Every joined player must reach a goal; then play freezes, the finish order shows, and after a few
/// seconds (or confirm) <see cref="WantsNextLevel"/> asks for the next level.
/// </summary>
public sealed class Match(Tuning tune, Sfx? sfx)
{
    public const float Dt = 1 / 60f;
    const int T = Level.TileSize;

    public Tuning Tune { get; } = tune;
    public Sfx? Sfx { get; } = sfx;
    public Level Level { get; private set; } = Level.Default();
    public List<(float X, float Y)> Spawns { get; private set; } = [];
    public List<Elevator> Elevators { get; private set; } = [];
    public List<Crate> Crates { get; private set; } = [];
    public Player?[] Players { get; } = new Player?[Level.MaxPlayers];
    public List<Particle> Particles { get; } = [];
    public bool SwitchOn { get; private set; }
    public float Time { get; private set; }
    /// <summary>Remembered per device across leaving and rejoining.</summary>
    public Dictionary<string, Color> SavedColors { get; } = [];
    public Dictionary<string, string> SavedNames { get; } = [];

    public bool Finishing { get; private set; }
    public float FinishTimer { get; private set; }
    public List<Finisher> FinishOrder { get; } = [];
    public bool WantsNextLevel { get; private set; }

    public Vector2 Camera { get; private set; }
    public float Zoom { get; private set; } = 1;
    bool cameraReady;

    public void Load(Level level)
    {
        Level = level;
        SwitchOn = false;
        Spawns = [.. level.Spawns().Select(s => CheckpointSpot(s))];
        if (Spawns.Count == 0)
        {
            Spawns.Add((T * 2, T));
        }
        BuildMovers();
        foreach (var p in Players.OfType<Player>())
        {
            p.Restart();
        }
        cameraReady = false;
        Finishing = false;
        WantsNextLevel = false;
        FinishOrder.Clear();
    }

    /// <summary>
    /// Each horizontal run of elevator (or mover) tiles is one platform, resting at the top of its tiles. Elevators
    /// rise until one free tile is left under the first ground above them, or to the bottom of a stop block (or the
    /// top of the level), then come back. Movers slide right until the next tile in their row is ground or a stop
    /// block (or the level edge), then come back.
    /// </summary>
    void BuildMovers()
    {
        Elevators = [];
        Crates = [];
        for (var y = 0; y < Level.Height; y++)
        {
            for (var x = 0; x < Level.Width; x++)
            {
                var t = TileAt(x, y);
                if (t == Tile.Crate)
                {
                    Crates.Add(new Crate(this, x, y));
                }
                if (t is not (Tile.Elevator or Tile.Mover) || TileAt(x - 1, y) == t)
                {
                    continue;
                }
                var n = 1;
                while (x + n < Level.Width && TileAt(x + n, y) == t)
                {
                    n++;
                }
                if (t == Tile.Mover)
                {
                    var end = x + n;
                    while (end < Level.Width && TileAt(end, y) is not (Tile.Solid or Tile.Stop))
                    {
                        end++;
                    }
                    Elevators.Add(new Elevator
                    {
                        Horizontal = true,
                        X = x * T,
                        Y = y * T,
                        W = n * T,
                        Min = x * T,
                        Max = (end - n) * T,
                        Dir = 1,
                        Wait = Tune.ElevatorWait,
                        PrevX = x * T,
                        PrevY = y * T,
                    });
                    continue;
                }
                // Highest the top can go: one free tile under ground (room for riders), or right under a stop block.
                var top = 0;
                for (var r = y - 1; r >= 0 && top == 0; r--)
                {
                    for (var c = x; c < x + n; c++)
                    {
                        if (TileAt(c, r) == Tile.Solid)
                        {
                            top = (r + 2) * T;
                            break;
                        }
                        if (TileAt(c, r) == Tile.Stop)
                        {
                            top = (r + 1) * T;
                            break;
                        }
                    }
                }
                Elevators.Add(new Elevator
                {
                    X = x * T,
                    Y = y * T,
                    W = n * T,
                    Min = Math.Min(y * T, top),
                    Max = y * T,
                    Dir = -1,
                    Wait = Tune.ElevatorWait,
                    PrevX = x * T,
                    PrevY = y * T,
                });
            }
        }
    }

    void UpdateElevators()
    {
        foreach (var e in Elevators)
        {
            e.PrevX = e.X;
            e.PrevY = e.Y;
            if (e.Min == e.Max)
            {
                continue;
            }
            if (e.Wait > 0)
            {
                e.Wait -= Dt;
                continue;
            }
            var target = e.Dir < 0 ? e.Min : e.Max;
            e.Pos = Approach(e.Pos, target, Tune.ElevatorSpeed * Dt);
            if (e.Pos == target)
            {
                e.Dir = -e.Dir;
                e.Wait = Tune.ElevatorWait;
            }
        }
    }

    // ---------------- tiles ----------------

    public Tile TileAt(int tx, int ty) => Level[tx, ty];

    public bool SolidAt(int tx, int ty)
    {
        if (tx < 0 || tx >= Level.Width)
        {
            return true;   // the side walls go on forever
        }
        if (ty < 0 || ty >= Level.Height)
        {
            return false;
        }
        var t = TileAt(tx, ty);
        return t == Tile.Solid || t == Tile.BlockA && SwitchOn || t == Tile.BlockB && !SwitchOn;
    }

    public bool RectHitsSolid(float x, float y, float w, float h) => ForTilesIn(x, y, w, h, (_, tx, ty) => SolidAt(tx, ty));

    /// <summary>Calls fn(tile, tx, ty) for each tile under a rectangle; stops (and returns true) as soon as fn does.</summary>
    public bool ForTilesIn(float x, float y, float w, float h, Func<Tile, int, int, bool> fn)
    {
        int x0 = (int)MathF.Floor(x / T), x1 = (int)MathF.Floor((x + w - Body.Eps) / T);
        int y0 = (int)MathF.Floor(y / T), y1 = (int)MathF.Floor((y + h - Body.Eps) / T);
        for (var ty = y0; ty <= y1; ty++)
        {
            for (var tx = x0; tx <= x1; tx++)
            {
                if (fn(TileAt(tx, ty), tx, ty))
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>True if any tile in column tx, from y down h, is solid.</summary>
    public bool ColHitsSolid(int tx, float y, float h)
    {
        int y0 = (int)MathF.Floor(y / T), y1 = (int)MathF.Floor((y + h - Body.Eps) / T);
        for (var ty = y0; ty <= y1; ty++)
        {
            if (SolidAt(tx, ty))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The height of a stair tile's walking surface at world x, or null if it isn't stairs. Stairs are a smooth 45 degree ramp.</summary>
    public float? SlopeSurface(int tx, int ty, float x)
    {
        var t = TileAt(tx, ty);
        if (t is not (Tile.StairsR or Tile.StairsL))
        {
            return null;
        }
        var local = Math.Clamp(x - tx * T, 0, T);
        return ty * T + (t == Tile.StairsR ? T - local : local);
    }

    public bool Touching(Body b, Tile tile) => ForTilesIn(b.X, b.Y, b.W, b.H, (t, _, _) => t == tile);

    // ---------------- bodies ----------------

    /// <summary>Players still playing are in play; those at a goal stay visible but no longer collide or move.</summary>
    public static bool InPlay(Player? p) => p is not null && !p.Finished;

    public static bool OverlapsX(Body a, Body b) => a.X < b.X + b.W - Body.Eps && a.X + a.W > b.X + Body.Eps;

    public static bool OverlapsY(Body a, Body b) => a.Y < b.Y + b.H - Body.Eps && a.Y + a.H > b.Y + Body.Eps;

    /// <summary>Everything that collides with everything else: crates and players still playing.</summary>
    public List<Body> Bodies() => [.. Crates, .. Players.Where(InPlay).Cast<Body>()];

    /// <summary>Can this still carry whoever stands on it?</summary>
    public bool IsSupport(ISupport? s) => s switch
    {
        Elevator e => Elevators.Contains(e),
        Crate c => Crates.Contains(c),
        Player p => InPlay(p) && Players.Contains(p),
        _ => false,
    };

    /// <summary>Where a normal-size player stands in a tile (a spawn or a checkpoint).</summary>
    public static (float X, float Y) CheckpointSpot((int X, int Y) tile) =>
        (tile.X * T + (T - Player.PW) / 2, (tile.Y + 1) * T - Player.PH);

    /// <summary>Each touched checkpoint shows the colour of a player using it (the lowest-numbered, so it doesn't flicker).</summary>
    public Dictionary<(int X, int Y), Color> CheckpointColors()
    {
        var colors = new Dictionary<(int X, int Y), Color>();
        foreach (var p in Players)
        {
            if (p?.Checkpoint is { } c)
            {
                colors.TryAdd(c, p.Color);
            }
        }
        return colors;
    }

    /// <summary>Flips the lever switch. Blocks that just became solid push bodies inside them up, or respawn them.</summary>
    public void FlipSwitch()
    {
        SwitchOn = !SwitchOn;
        foreach (var b in Bodies())
        {
            if (!RectHitsSolid(b.X, b.Y, b.W, b.H))
            {
                continue;
            }
            var freed = false;
            for (var dy = 2; dy <= T * 3; dy += 2)
            {
                if (!RectHitsSolid(b.X, b.Y - dy, b.W, b.H))
                {
                    b.Y -= dy;
                    freed = true;
                    break;
                }
            }
            if (!freed)
            {
                b.Die();
            }
        }
    }

    /// <summary>Bodies that end up inside each other (shared spawn, switch blocks...) get nudged apart a little each step.</summary>
    void SeparateBodies()
    {
        const float push = 1.5f;
        var list = Bodies();
        for (var i = 0; i < list.Count; i++)
        {
            for (var j = i + 1; j < list.Count; j++)
            {
                var (a, b) = (list[i], list[j]);
                if (!OverlapsX(a, b) || !OverlapsY(a, b))
                {
                    continue;
                }
                var d = a.X + a.W / 2 - (b.X + b.W / 2);
                var dir = MathF.Abs(d) > Body.Eps ? MathF.Sign(d) : -1;
                if (!RectHitsSolid(a.X + dir * push, a.Y, a.W, a.H))
                {
                    a.X += dir * push;
                }
                if (!RectHitsSolid(b.X - dir * push, b.Y, b.W, b.H))
                {
                    b.X -= dir * push;
                }
            }
        }
    }

    // ---------------- particles ----------------

    public void Burst(float x, float y, Color color, int n, float speed, float life = 0.6f)
    {
        for (var i = 0; i < n; i++)
        {
            var a = Random.Shared.NextSingle() * MathF.Tau;
            var s = speed * (0.3f + Random.Shared.NextSingle() * 0.7f);
            Particles.Add(new Particle
            {
                X = x,
                Y = y,
                Vx = MathF.Cos(a) * s,
                Vy = MathF.Sin(a) * s - speed * 0.3f,
                Life = life,
                Max = life,
                Color = color,
                Size = 2 + Random.Shared.NextSingle() * 3,
            });
        }
    }

    void UpdateParticles()
    {
        foreach (var q in Particles)
        {
            q.Vy += Tune.Gravity * 0.5f * Dt;
            q.X += q.Vx * Dt;
            q.Y += q.Vy * Dt;
            q.Life -= Dt;
        }
        Particles.RemoveAll(q => q.Life <= 0);
    }

    static Color RandomColor() => Art.ColorChoices[Random.Shared.Next(Art.ColorChoices.Length)];

    // ---------------- joining, goals ----------------

    /// <summary>Unjoined devices pressing jump or start join (in the first free slot); joined ones pressing leave go.</summary>
    HashSet<Player> JoinAndLeave(IReadOnlyDictionary<string, Controls> devices)
    {
        var joined = new HashSet<Player>();
        foreach (var (id, s) in devices)
        {
            var slot = Array.FindIndex(Players, p => p?.DeviceId == id);
            if (slot >= 0)
            {
                if (s.Hit("leave"))
                {
                    var p = Players[slot]!;
                    Burst(p.X + p.W / 2, p.Y + p.H / 2, p.Color, 16, 200);
                    Players[slot] = null;
                }
                continue;
            }
            if (!s.Hit("jump") && !s.Hit("start"))
            {
                continue;
            }
            slot = Array.IndexOf(Players, null);
            if (slot >= 0)
            {
                var p = Players[slot] = new Player(this, slot, id, s.Name);
                joined.Add(p);
                Burst(p.X + p.W / 2, p.Y + p.H / 2, p.Color, 16, 200);
            }
        }
        return joined;
    }

    public void ReachGoal(Player p)
    {
        p.Finished = true;
        p.Vx = 0;
        p.Vy = 0;
        FinishOrder.Add(new(p.Slot, p.Color, p.Label));
        Sfx?.Goal(p.Slot);
        for (var i = 0; i < 2; i++)
        {
            Burst(p.X + p.W / 2, p.Y, RandomColor(), 16, 350, 1);
        }
    }

    /// <summary>The level ends once every joined player is at a goal (checked each step, so it also ends when the last one still playing leaves).</summary>
    void CheckAllFinished()
    {
        var joined = Players.OfType<Player>().ToList();
        if (Finishing || joined.Count == 0 || !joined.All(p => p.Finished))
        {
            return;
        }
        Finishing = true;
        FinishTimer = Tune.FinishTime;
        Sfx?.LevelComplete();
        foreach (var p in joined)
        {
            Burst(p.X + p.W / 2, p.Y, p.Color, 24, 450, 1.2f);
        }
    }

    void UpdateFinish(IReadOnlyDictionary<string, Controls> devices, Vector2 screen)
    {
        FinishTimer -= Dt;
        if (Random.Shared.NextSingle() < 0.3f)
        {
            // Confetti from the top of the screen.
            Particles.Add(new Particle
            {
                X = Camera.X + (Random.Shared.NextSingle() - 0.5f) * screen.X / Zoom,
                Y = Camera.Y - screen.Y / 2 / Zoom,
                Vx = (Random.Shared.NextSingle() - 0.5f) * 80,
                Vy = 60,
                Life = 2.5f,
                Max = 2.5f,
                Color = RandomColor(),
                Size = 4,
            });
        }
        var skip = FinishTimer < Tune.FinishTime - 1 && devices.Values.Any(d => d.Hit("confirm"));
        WantsNextLevel |= FinishTimer <= 0 || skip;
    }

    // ---------------- the step ----------------

    /// <summary>One fixed step of the game. Devices are this step's controls, by device id.</summary>
    public void Step(IReadOnlyDictionary<string, Controls> devices, Vector2 screen)
    {
        Time += Dt;
        if (Finishing)
        {
            Sfx?.Silence();
            UpdateFinish(devices, screen);
            UpdateParticles();
            UpdateCamera(screen, snap: false);
            return;
        }
        var justJoined = JoinAndLeave(devices);
        foreach (var b in Bodies())
        {
            b.PrevX = b.X;
            b.PrevY = b.Y;
            b.Pushed = false;
        }
        UpdateElevators();
        // Bottom-up, so whatever a body stands on has already moved (for carrying).
        foreach (var b in Bodies().OrderByDescending(b => b.Y + b.H))
        {
            if (b is Crate crate)
            {
                crate.Update();
            }
            else if (b is Player p && InPlay(p) && !justJoined.Contains(p))
            {
                p.Update(devices.GetValueOrDefault(p.DeviceId));
            }
        }
        SeparateBodies();
        LoopSounds();
        CheckAllFinished();
        UpdateParticles();
        UpdateCamera(screen, snap: false);
    }

    /// <summary>
    /// Moving platforms screech while moving with a player aboard (higher going up or right). Crates scrape while
    /// pushed along the ground, held a few steps so it doesn't stutter.
    /// </summary>
    void LoopSounds()
    {
        if (Sfx is null)
        {
            return;
        }
        var scree = new Dictionary<int, int>();
        for (var i = 0; i < Elevators.Count; i++)
        {
            var e = Elevators[i];
            var d = e.Horizontal ? e.PrevX - e.X : e.Y - e.PrevY;
            if (d != 0 && Players.Any(p => InPlay(p) && p!.StandingOn == e))
            {
                scree[i] = MathF.Sign(d);
            }
        }
        Sfx.Loop("scree", scree, Time, 0.3);

        var scrape = new Dictionary<int, int>();
        for (var i = 0; i < Crates.Count; i++)
        {
            var c = Crates[i];
            c.ScrapeHold = c.Pushed && c.Grounded && MathF.Abs(c.X - c.PrevX) > 0.1f ? 5 : Math.Max(0, c.ScrapeHold - 1);
            if (c.ScrapeHold > 0)
            {
                scrape[i] = 1;
            }
        }
        Sfx.Loop("scrape", scrape, Time, 0.16);
    }

    /// <summary>Follows the players still playing (once everyone's done, frames them all), zooming to fit them.</summary>
    public void UpdateCamera(Vector2 screen, bool snap)
    {
        float lw = Level.Width * T, lh = Level.Height * T;
        var active = Players.Any(InPlay) ? Players.Where(InPlay).Cast<Player>().ToList() : Players.OfType<Player>().ToList();
        float x0 = 0, y0 = 0, x1 = lw, y1 = lh;
        if (active.Count > 0)
        {
            x0 = active.Min(p => p.X) - T * 5;
            x1 = active.Max(p => p.X + p.W) + T * 5;
            y0 = active.Min(p => p.Y) - T * 4;
            y1 = active.Max(p => p.Y + p.H) + T * 3;
        }
        var fitLevel = MathF.Min(screen.X / lw, screen.Y / lh);
        var minZoom = MathF.Max(0.2f, MathF.Min(fitLevel, 2));
        var zoom = MathF.Max(MathF.Min(MathF.Min(screen.X / (x1 - x0), screen.Y / (y1 - y0)), 2), minZoom);
        var k = snap || !cameraReady ? 1 : 0.08f;
        Zoom += (zoom - Zoom) * k;
        float halfW = screen.X / 2 / Zoom, halfH = screen.Y / 2 / Zoom;
        var cx = lw <= halfW * 2 ? lw / 2 : Math.Clamp((x0 + x1) / 2, halfW, lw - halfW);
        var cy = lh <= halfH * 2 ? lh / 2 : Math.Clamp((y0 + y1) / 2, halfH, lh - halfH);
        Camera += (new Vector2(cx, cy) - Camera) * k;
        cameraReady = true;
    }

    public static float Approach(float v, float target, float step) =>
        v < target ? MathF.Min(v + step, target) : MathF.Max(v - step, target);
}
