using System.Numerics;
using Motorwerk;

namespace Barrage;

/// <summary>
/// A tank on the field. Pos is the middle of its treads. Angle is degrees (0 = right, 90 = up), power 0-1000.
/// Chute is true while it drifts down under a parachute.
/// </summary>
record Tank(int Seat, Vector2 Pos, float Health, float Angle, float Power, int Weapon, int LastHitBy = -1, float? FallFrom = null, float Vy = 0, bool Chute = false);

/// <summary>A shell in the air. Ghost shells (fired at exactly the ghost power) pass through the ground. Trail is which trail of the round it draws.</summary>
record Shell(int Owner, Weapon Weapon, Vector2 Pos, Vector2 Vel, int Trail, bool Ghost, float Age = 0);

/// <summary>An explosion's fireball, for show (the damage is done the moment it appears).</summary>
record Blast(Vector2 Pos, float Radius, Color Color, float Age = 0);

/// <summary>What a CPU tank has decided to do this turn.</summary>
record CpuPlan(float FromAngle, float FromPower, float Angle, float Power, int Weapon);

enum Phase { Aim, Flying, RoundOver }

/// <summary>One round: tanks take turns until at most one is left.</summary>
sealed class PlayScene(Match match) : Scene
{
    const float BlastSeconds = 0.6f;
    const float TankHalfWidth = 16;
    const float SettleSeconds = 0.35f;
    const float TrailSpacing = 6;
    /// <summary>The shortest time between two aim (or two power) sounds while a button is held.</summary>
    const float AdjustSoundGap = 0.07f;
    /// <summary>A bouncing shell that comes off the ground slower than this goes off instead.</summary>
    const float MinBounceSpeed = 60;

    readonly Random random = new();
    readonly Dictionary<string, float> holds = [];
    readonly int[] earned = new int[match.Players.Count];
    /// <summary>The dotted path of every shell fired this round, left on screen to help aim later shots. Volley numbers each firing.</summary>
    readonly List<(int Seat, int Volley, List<Vector2> Path)> trails = [];
    int volley;
    Engine engine = null!;
    Tuning tune = null!;
    Terrain terrain = null!;
    Sky sky = null!;
    Vector2 screen;
    EdgeMode edges;
    Phase phase = Phase.Aim;
    int turn;
    float wind;
    float settle;
    float quitTimer;
    float cpuTimer;
    float time;
    double aimSoundAt;
    double powerSoundAt;
    double wipeSoundAt;
    CpuPlan? plan;
    string banner = "";

    public override void Enter(Engine engine)
    {
        this.engine = engine;
        tune = match.Tune;
        screen = engine.ScreenSize;
        Background = Color.Hex("#1d2b4a");
        var seed = random.Next();
        terrain = Terrain.Generate(seed, screen.X);
        sky = Sky.Generate(seed, screen);
        edges = match.Options.Edges == EdgeMode.Random ? (EdgeMode)random.Next(3) : match.Options.Edges;
        wind = match.Options.Wind == WindMode.None ? 0 : (random.NextSingle() * 2 - 1) * tune.MaxWind;

        var count = match.Players.Count;
        var slot = screen.X / count;
        var order = Enumerable.Range(0, count).OrderBy(_ => random.Next()).ToArray();
        for (var i = 0; i < count; i++)
        {
            var x = slot * (i + 0.5f) + (random.NextSingle() - 0.5f) * slot * 0.4f;
            x = Math.Clamp(x, 40, screen.X - 40);
            terrain.Flatten(x, TankHalfWidth + 6);
            World.Create(new Tank(
                order[i],
                new Vector2(x, terrain.HeightAt(x)),
                tune.TankHealth,
                x < screen.X / 2 ? 60 : 120,
                tune.StartPower,
                0));
        }

        World.Create(new Transform(new(24, 690)), new Label(
            "{aim_left}{aim_right} aim     {power_up}{power_down} power     {weapon_prev}{weapon_next} weapon     hold {fire_left} + {fire_right} to fire     {back} quit",
            Color.White, 18));

        StartTurn((match.Round - 1) % count);

        Updates.Add(HandleBack);
        Updates.Add(Aim);
        Updates.Add(FlyShells);
        Updates.Add(AgeBlasts);
        Updates.Add(DropTanks);
        Updates.Add(Resolve);
        Draws.Insert(0, DrawWorld);
    }

    Commander Player(int seat) => match.Players[seat];

    IEnumerable<(Entity Entity, Tank Tank)> Tanks() => World.Query<Tank>().Select(t => (t.Item1, t.Item2));

    (Entity Entity, Tank Tank)? Active() => Tanks().Where(t => t.Tank.Seat == turn).Select(t => ((Entity, Tank)?)t).FirstOrDefault();

    /// <summary>A damaged tank can't fire as hard: its top power is its health as a share of full health.</summary>
    float MaxPower(Tank tank) => 1000 * Math.Clamp(tank.Health / tune.TankHealth, 0, 1);

    void HandleBack(World w, Frame f)
    {
        quitTimer = Math.Max(0, quitTimer - f.Dt);
        if (!f.Engine.Actions.PressedByAnyone("back"))
        {
            return;
        }
        if (quitTimer > 0)
        {
            f.Engine.Scenes.Switch("title");
            return;
        }
        quitTimer = 2;
    }

    void StartTurn(int seat)
    {
        turn = seat;
        phase = Phase.Aim;
        holds.Clear();
        cpuTimer = 0;
        plan = null;
        if (Active() is not { } active)
        {
            return;
        }
        var player = Player(seat);
        var tank = active.Tank;
        tank = tank with
        {
            Weapon = player.Count(match.Weapons[tank.Weapon]) > 0 ? tank.Weapon : 0,
            Power = Math.Min(tank.Power, MaxPower(tank)),
        };
        World.Set(active.Entity, tank);
        banner = $"{player.Name}'s turn";
        Sounds.Play(engine, Sfx.Turn, 0.5f);
        if (player.Cpu)
        {
            plan = PlanCpuShot(tank, player);
        }
    }

    void NextTurn()
    {
        var seats = Tanks().Select(t => t.Tank.Seat).OrderBy(s => s).ToList();
        var next = seats.FirstOrDefault(s => s > turn, seats.FirstOrDefault());
        if (match.Options.Wind == WindMode.PerShot)
        {
            wind = Math.Clamp(wind + (random.NextSingle() * 2 - 1) * tune.WindChange, -tune.MaxWind, tune.MaxWind);
        }
        StartTurn(next);
    }

    /// <summary>How much a held button changes a value this frame: one step on the press, then faster the longer it's held.</summary>
    float Repeat(ActionMap actions, string action, int player, float dt, float step, float speed)
    {
        if (!actions.Held(action, player))
        {
            holds[action] = 0;
            return 0;
        }
        var held = holds.GetValueOrDefault(action);
        holds[action] = held + dt;
        if (held == 0)
        {
            return step;
        }
        return held < 0.3f ? 0 : speed * dt * (held > 1.5f ? 3 : 1);
    }

    void Aim(World w, Frame f)
    {
        if (phase != Phase.Aim || Active() is not { } active)
        {
            return;
        }
        var (entity, tank) = active;
        var player = Player(tank.Seat);
        if (plan is { } p)
        {
            cpuTimer += f.Dt;
            var t = Math.Min(1, cpuTimer / tune.CpuThinkSeconds);
            var eased = t * t * (3 - 2 * t);
            var moved = tank with
            {
                Angle = p.FromAngle + (p.Angle - p.FromAngle) * eased,
                Power = p.FromPower + (p.Power - p.FromPower) * eased,
                Weapon = p.Weapon,
            };
            AdjustSounds(tank, moved, f.Time);
            Wipe(tank, moved, f.Time);
            tank = moved;
            w.Set(entity, tank);
            if (t >= 1)
            {
                Fire(tank, player);
            }
            return;
        }

        var actions = f.Engine.Actions;
        var input = BarrageGame.InputFor(f.Engine, tank.Seat);
        var angle = tank.Angle
            + Repeat(actions, "aim_left", input, f.Dt, 1, tune.AimSpeed)
            - Repeat(actions, "aim_right", input, f.Dt, 1, tune.AimSpeed);
        var power = tank.Power
            + Repeat(actions, "power_up", input, f.Dt, 5, tune.PowerSpeed)
            - Repeat(actions, "power_down", input, f.Dt, 5, tune.PowerSpeed);
        var weapon = tank.Weapon;
        var step = actions.Pressed("weapon_next", input) ? 1 : actions.Pressed("weapon_prev", input) ? -1 : 0;
        if (step != 0)
        {
            var n = match.Weapons.Length;
            weapon = Enumerable.Range(1, n)
                .Select(i => ((tank.Weapon + step * i) % n + n) % n)
                .First(i => player.Count(match.Weapons[i]) > 0);
            Sounds.Play(f.Engine, Sfx.Tick, 0.6f);
        }
        var adjusted = tank with
        {
            Angle = Math.Clamp(angle, 0, 180),
            Power = Math.Clamp(power, 0, MaxPower(tank)),
            Weapon = weapon,
        };
        AdjustSounds(tank, adjusted, f.Time);
        Wipe(tank, adjusted, f.Time);
        tank = adjusted;
        w.Set(entity, tank);

        var bothHeld = actions.Held("fire_left", input) && actions.Held("fire_right", input);
        var justPressed = actions.Pressed("fire_left", input) || actions.Pressed("fire_right", input);
        if (bothHeld && justPressed)
        {
            Fire(tank, player);
        }
    }

    /// <summary>A turret whirr while the angle changes and a blip while the power changes, spaced out while a button is held.</summary>
    void AdjustSounds(Tank before, Tank after, double now)
    {
        if (MathF.Abs(after.Angle - before.Angle) > 0.01f && now - aimSoundAt >= AdjustSoundGap)
        {
            Sounds.Play(engine, Sfx.Aim, 0.35f);
            aimSoundAt = now;
        }
        if (MathF.Abs(after.Power - before.Power) > 0.01f && now - powerSoundAt >= AdjustSoundGap)
        {
            Sounds.Play(engine, Sfx.Power, 0.3f);
            powerSoundAt = now;
        }
    }

    /// <summary>
    /// Turning the barrel wipes it through the earth like a windscreen wiper, clearing the dirt it sweeps through, so a
    /// tank buried by a dirt bomb can dig its way out. A soft scrape plays while it's clearing something.
    /// </summary>
    void Wipe(Tank before, Tank after, double now)
    {
        if (tune.WiperReach <= 0 || MathF.Abs(after.Angle - before.Angle) < 0.01f)
        {
            return;
        }
        var pivot = after.Pos + new Vector2(0, -14); // where the barrel turns, as in Art.DrawTank
        if (terrain.Sweep(pivot, tune.WiperReach, before.Angle, after.Angle) && now - wipeSoundAt >= 0.15)
        {
            Sounds.Play(engine, Sfx.Dirt, 0.25f);
            wipeSoundAt = now;
        }
    }

    static Vector2 Muzzle(Tank tank) => Art.Muzzle(tank.Pos, tank.Angle);

    void Fire(Tank tank, Commander player)
    {
        var weapon = match.Weapons[tank.Weapon];
        if (!weapon.Unlimited)
        {
            match.Update(player with { Ammo = player.Ammo.SetItem(weapon.Name, player.Count(weapon) - 1) });
        }
        // power is fired as a whole number, so "exactly 800" is something you can dial in
        var power = MathF.Round(tank.Power);
        var ghost = power == tune.GhostPower;
        volley++;
        for (var i = 0; i < weapon.Shots; i++)
        {
            var angle = tank.Angle + (i - (weapon.Shots - 1) / 2f) * weapon.Spread;
            var from = Muzzle(tank);
            trails.Add((tank.Seat, volley, [from]));
            World.Create(new Shell(tank.Seat, weapon, from, Ballistics.Launch(angle, power, tune), trails.Count - 1, ghost));
        }
        Sounds.Play(engine, ghost ? Sfx.Ghost : weapon.Radius >= 45 ? Sfx.BigFire : Sfx.Fire, 0.8f);
        phase = Phase.Flying;
        settle = 0;
        banner = ghost ? "Ghost shot!" : "";
    }

    void FlyShells(World w, Frame f)
    {
        foreach (var (e, shell) in w.Query<Shell>())
        {
            var moved = shell.Pos + shell.Vel * f.Dt;
            var (pos, vel) = Ballistics.Edges(moved, Ballistics.Step(shell.Vel, wind, f.Dt, tune), edges, screen.X, tune);
            if (moved.X < 0 || moved.X > screen.X)
            {
                if (edges == EdgeMode.Wrap)
                {
                    Sounds.Play(f.Engine, Sfx.Wrap, 0.5f);
                }
                if (edges == EdgeMode.Rubber)
                {
                    Sounds.Play(f.Engine, Sfx.Bounce, 0.6f);
                }
            }
            if (pos.X < -100 || pos.X > screen.X + 100 || pos.Y > Terrain.Bottom)
            {
                w.Destroy(e);
                continue;
            }
            var hitTank = Tanks().Any(t =>
                (t.Tank.Seat != shell.Owner || shell.Age > 0.25f) &&
                new RectF(t.Tank.Pos.X - TankHalfWidth, t.Tank.Pos.Y - 18, TankHalfWidth * 2, 18).Contains(pos));
            var hitGround = !shell.Ghost && terrain.Solid(pos);
            // a bouncer hops back up off the ground (from where it was, still in the air) until its bounces run out
            if (hitGround && !hitTank && shell.Weapon.Bounces > 0 && MathF.Abs(vel.Y) * 0.6f >= MinBounceSpeed && !terrain.Solid(shell.Pos))
            {
                Sounds.Play(f.Engine, Sfx.Bounce, 0.6f);
                w.Set(e, shell with
                {
                    Vel = new Vector2(vel.X * 0.75f, -MathF.Abs(vel.Y) * 0.6f),
                    Weapon = shell.Weapon with { Bounces = shell.Weapon.Bounces - 1 },
                    Age = shell.Age + f.Dt,
                });
                continue;
            }
            if (hitTank || hitGround)
            {
                w.Destroy(e);
                Explode(pos, shell.Weapon.Radius, shell.Weapon.Damage, shell.Weapon.Dirt, shell.Owner, Color.Hex(shell.Weapon.Color));
                ThrowBomblets(shell, pos);
                continue;
            }
            // a splitter breaks up at the top of its flight, when it stops rising
            if (shell.Weapon.Split > 0 && shell.Vel.Y < 0 && vel.Y >= 0)
            {
                w.Destroy(e);
                SplitShell(shell, pos, vel);
                continue;
            }
            w.Set(e, shell with
            {
                Pos = pos,
                Vel = vel,
                Age = shell.Age + f.Dt,
            });
            if (shell.Trail >= 0 && shell.Trail < trails.Count)
            {
                var path = trails[shell.Trail].Path;
                if (Vector2.Distance(path[^1], pos) >= TrailSpacing)
                {
                    path.Add(pos);
                }
            }
        }
    }

    /// <summary>Breaks a shell into its Split pieces, fanned out around the way it was going, each leaving its own trail.</summary>
    void SplitShell(Shell shell, Vector2 pos, Vector2 vel)
    {
        Sounds.Play(engine, Sfx.Split, 0.6f);
        var pieces = shell.Weapon.Split;
        var heading = MathF.Atan2(vel.Y, vel.X);
        var speed = vel.Length();
        for (var i = 0; i < pieces; i++)
        {
            var turn = (i - (pieces - 1) / 2f) * shell.Weapon.Spread * MathF.PI / 180;
            trails.Add((shell.Owner, volley, [pos]));
            World.Create(shell with
            {
                Weapon = shell.Weapon with { Split = 0 },
                Pos = pos,
                Vel = new Vector2(MathF.Cos(heading + turn), MathF.Sin(heading + turn)) * speed,
                Trail = trails.Count - 1,
            });
        }
    }

    /// <summary>Throws a weapon's bomblets up out of its blast: smaller, weaker bombs that leave no trail.</summary>
    void ThrowBomblets(Shell shell, Vector2 pos)
    {
        var bomblet = shell.Weapon with
        {
            Bomblets = 0,
            Bounces = 0,
            Radius = shell.Weapon.Radius * 0.6f,
            Damage = shell.Weapon.Damage * 0.5f,
        };
        for (var i = 0; i < shell.Weapon.Bomblets; i++)
        {
            var angle = (40 + random.NextSingle() * 100) * MathF.PI / 180;
            var speed = 250 + random.NextSingle() * 250;
            World.Create(new Shell(shell.Owner, bomblet, pos - new Vector2(0, 6), new Vector2(MathF.Cos(angle), -MathF.Sin(angle)) * speed, -1, false));
        }
    }

    /// <summary>Digs (or piles) the ground and hurts every tank in reach, crediting the owner for anything it finishes off.</summary>
    void Explode(Vector2 at, float radius, float damage, bool dirt, int owner, Color color)
    {
        terrain.Blast(at, radius, dirt);
        World.Create(new Blast(at, radius, dirt ? color : Color.Hex("#ff9a3c")));
        Sounds.Play(engine, dirt ? Sfx.Dirt : radius >= 80 ? Sfx.BigExplode : Sfx.Explode, 0.7f);
        foreach (var (e, tank) in Tanks())
        {
            var distance = Vector2.Distance(at, tank.Pos - new Vector2(0, 8));
            var reach = radius + TankHalfWidth;
            if (distance >= reach * 1.5f)
            {
                continue;
            }
            // tanks near the blast are credited to its owner too, in case the ground gives way under them
            var hurt = distance < reach ? damage : 0;
            World.Set(e, tank with
            {
                Health = tank.Health - hurt,
                LastHitBy = owner,
            });
        }
    }

    void AgeBlasts(World w, Frame f)
    {
        time += f.Dt;
        foreach (var (e, blast) in w.Query<Blast>())
        {
            if (blast.Age + f.Dt > BlastSeconds)
            {
                w.Destroy(e);
                continue;
            }
            w.Set(e, blast with { Age = blast.Age + f.Dt });
        }
    }

    /// <summary>Tanks fall when the ground under them is blown away (and get hurt by long falls), or rise when dirt buries them.</summary>
    void DropTanks(World w, Frame f)
    {
        foreach (var (e, tank) in Tanks())
        {
            var ground = terrain.HeightAt(tank.Pos.X);
            if (tank.Pos.Y > ground + 0.5f && tank.FallFrom is null)
            {
                w.Set(e, tank with { Pos = tank.Pos with { Y = ground } });
                continue;
            }
            if (tank.Pos.Y >= ground - 0.5f && tank.FallFrom is null)
            {
                continue;
            }
            var from = tank.FallFrom ?? tank.Pos.Y;
            // once a fall gets long enough to hurt, a parachute opens if the player has one (and it's used up)
            var chute = tank.Chute;
            var owner = Player(tank.Seat);
            if (!chute && ground - from > tune.SafeFall && tank.Pos.Y - from > tune.SafeFall / 2 && owner.Parachutes > 0)
            {
                match.Update(owner with { Parachutes = owner.Parachutes - 1 });
                Sounds.Play(f.Engine, Sfx.Chute, 0.7f);
                chute = true;
            }
            var vy = chute ? Math.Min(tank.Vy + tune.Gravity * f.Dt, tune.ParachuteSpeed) : tank.Vy + tune.Gravity * f.Dt;
            var y = tank.Pos.Y + vy * f.Dt;
            if (y < ground)
            {
                w.Set(e, tank with
                {
                    Pos = tank.Pos with { Y = y },
                    Vy = vy,
                    FallFrom = from,
                    Chute = chute,
                });
                continue;
            }
            var fall = ground - from;
            if (fall > tune.SafeFall && !chute)
            {
                Sounds.Play(f.Engine, Sfx.Land, 0.7f);
            }
            w.Set(e, tank with
            {
                Pos = tank.Pos with { Y = ground },
                Vy = 0,
                FallFrom = null,
                Chute = false,
                Health = chute ? tank.Health : tank.Health - Math.Max(0, fall - tune.SafeFall) * tune.FallDamage,
            });
        }
    }

    /// <summary>Once everything has stopped moving: blow up the dead tanks, then end the round or pass the turn on.</summary>
    void Resolve(World w, Frame f)
    {
        if (phase != Phase.Flying)
        {
            return;
        }
        var busy = w.Query<Shell>().Any() || w.Query<Blast>().Any() || Tanks().Any(t => t.Tank.FallFrom is not null);
        settle = busy ? 0 : settle + f.Dt;
        if (settle < SettleSeconds)
        {
            return;
        }
        settle = 0;

        var dead = Tanks().Where(t => t.Tank.Health <= 0 || t.Tank.Pos.Y >= Terrain.Bottom - 1).ToList();
        foreach (var (e, tank) in dead)
        {
            w.Destroy(e);
            var killer = tank.LastHitBy;
            if (killer >= 0 && killer != tank.Seat)
            {
                var k = Player(killer);
                match.Update(k with
                {
                    Money = k.Money + tune.KillBonus,
                    Kills = k.Kills + 1,
                });
                earned[killer] += tune.KillBonus;
            }
            Sounds.Play(f.Engine, Sfx.TankDie, 0.9f);
            Explode(tank.Pos - new Vector2(0, 8), 44, 30, false, killer, Color.White);
        }
        if (dead.Count > 0)
        {
            return;
        }

        if (Tanks().Count() <= 1)
        {
            EndRound();
            return;
        }
        NextTurn();
    }

    void EndRound()
    {
        phase = Phase.RoundOver;
        Sounds.Play(engine, Sfx.Win, 0.7f);
        var winner = Tanks().Select(t => (int?)t.Tank.Seat).FirstOrDefault();
        foreach (var player in match.Players.ToList())
        {
            var won = player.Seat == winner;
            var bonus = tune.RoundMoney + (won ? tune.WinBonus : 0);
            earned[player.Seat] += bonus;
            match.Update(player with
            {
                Money = player.Money + bonus,
                Wins = player.Wins + (won ? 1 : 0),
            });
        }
        banner = winner is { } seat ? $"{Player(seat).Name} wins round {match.Round}!" : $"Nobody survived round {match.Round}!";
        var last = match.Round >= match.Rounds;
        var next = World.Create(new Transform(new(screen.X / 2 - 170, 560)), new Button(last ? "Final results" : "To the shop", new(340, 52), e =>
        {
            Sounds.Play(e, Sfx.Click, 0.6f);
            match.Round++;
            if (last)
            {
                BarrageGame.Go(e, "results", () => new ResultsScene(match));
                return;
            }
            BarrageGame.Go(e, "shop", () => new ShopScene(match, 0));
        }));
        World.Res<UiState>().Focused = next;
    }

    /// <summary>
    /// Easy CPUs pick everything at random. Normal and hard ones try a spread of angles and powers against the nearest
    /// enemy, keep the shot that would land closest, then misjudge the power a little (normal) or barely (hard).
    /// </summary>
    CpuPlan PlanCpuShot(Tank me, Commander player)
    {
        var maxPower = MaxPower(me);
        var owned = Enumerable.Range(0, match.Weapons.Length).Where(i => player.Count(match.Weapons[i]) > 0).ToList();
        var level = player.Level;
        if (level == CpuLevel.Easy)
        {
            return new CpuPlan(me.Angle, me.Power, random.NextSingle() * 180, random.NextSingle() * maxPower, owned[random.Next(owned.Count)]);
        }

        var target = Tanks().Where(t => t.Tank.Seat != me.Seat).OrderBy(t => MathF.Abs(t.Tank.Pos.X - me.Pos.X)).First().Tank;
        var right = target.Pos.X > me.Pos.X;
        var angleStep = level == CpuLevel.Hard ? 2 : 4;
        var powerStep = level == CpuLevel.Hard ? 5 : 10;
        // with open edges only shots towards the target make sense; wrapping and bouncing shots can go either way
        var angles = edges == EdgeMode.Open
            ? Enumerable.Range(0, 60 / angleStep + 1).Select(i => right ? 20f + i * angleStep : 160f - i * angleStep)
            : Enumerable.Range(0, 152 / angleStep + 1).Select(i => 10f + i * angleStep);
        var best = (Angle: me.Angle, Power: me.Power, Miss: float.MaxValue);
        foreach (var angle in angles)
        {
            for (var power = 100f; power <= maxPower; power += powerStep)
            {
                var hit = Ballistics.Predict(Muzzle(me with { Angle = angle }), angle, power, wind, terrain, tune, screen.X, edges);
                var miss = hit is { } h ? Vector2.Distance(h, target.Pos) : float.MaxValue;
                if (miss < best.Miss)
                {
                    best = (angle, power, miss);
                }
            }
        }

        var distance = Vector2.Distance(me.Pos, target.Pos);
        var weapons = owned
            .Where(i => !match.Weapons[i].Dirt)
            .OrderByDescending(i => match.Weapons[i].Damage * match.Weapons[i].Shots)
            .ToList();
        // hard CPUs won't fire a blast big enough to catch themselves
        var weapon = level == CpuLevel.Hard
            ? weapons.FirstOrDefault(i => match.Weapons[i].Radius + TankHalfWidth * 2 < distance, 0)
            : random.NextSingle() < 0.6f ? weapons[0] : weapons[random.Next(weapons.Count)];
        var error = level == CpuLevel.Hard ? tune.CpuErrorHard : tune.CpuErrorNormal;
        var power2 = Math.Clamp(best.Power + (random.NextSingle() * 2 - 1) * error, 0, maxPower);
        return new CpuPlan(me.Angle, me.Power, best.Angle, power2, weapon);
    }

    void DrawWorld(World w, IRenderer r)
    {
        sky.Draw(r);
        DrawTrails(r);
        terrain.Draw(r);
        DrawEdges(r);

        foreach (var (_, tank) in Tanks())
        {
            DrawTank(r, tank, Player(tank.Seat), tank.Seat == turn && phase == Phase.Aim);
        }
        foreach (var (_, shell) in w.Query<Shell>())
        {
            var color = Color.Hex(shell.Weapon.Color);
            r.FillRect(new RectF(shell.Pos - new Vector2(3), new(6, 6)), shell.Ghost ? color with { A = (byte)(120 + 100 * MathF.Sin(time * 30)) } : color);
        }
        foreach (var (_, blast) in w.Query<Blast>())
        {
            var grow = 0.4f + 0.6f * Math.Min(1, blast.Age / 0.15f);
            var alpha = (byte)(230 * (1 - blast.Age / BlastSeconds));
            Art.Disc(r, blast.Pos, blast.Radius * grow, blast.Color with { A = alpha });
            Art.Disc(r, blast.Pos, blast.Radius * grow * 0.55f, Color.Hex("#fff3a0") with { A = alpha });
        }

        DrawHud(r);
        r.FillRect(new RectF(0, 680, screen.X, 40), Color.Black with { A = 150 });

        if (phase == Phase.RoundOver)
        {
            DrawRoundOver(r);
        }
    }

    /// <summary>
    /// Every shot of the round as dots in its player's colour. Each player's latest shot is the clearest, and the
    /// player whose turn it is sees their own shots more clearly than everyone else's.
    /// </summary>
    void DrawTrails(IRenderer r)
    {
        var latest = trails.GroupBy(t => t.Seat).ToDictionary(g => g.Key, g => g.Max(t => t.Volley));
        foreach (var (seat, shot, path) in trails)
        {
            var newest = shot == latest[seat];
            var alpha = seat == turn ? (newest ? 230 : 130) : (newest ? 100 : 55);
            var color = Player(seat).Color with { A = (byte)alpha };
            foreach (var point in path)
            {
                r.FillRect(new RectF(point - new Vector2(1.5f), new(3, 3)), color);
            }
        }
    }

    /// <summary>Rubber walls are solid bright bars; wrapping edges are dashed, like a doorway to the other side.</summary>
    void DrawEdges(IRenderer r)
    {
        if (edges == EdgeMode.Rubber)
        {
            r.FillRect(new RectF(0, 56, 5, 624), Color.Hex("#ff70b0"));
            r.FillRect(new RectF(screen.X - 5, 56, 5, 624), Color.Hex("#ff70b0"));
        }
        if (edges != EdgeMode.Wrap)
        {
            return;
        }
        for (var y = 60f; y < 680; y += 24)
        {
            r.FillRect(new RectF(0, y, 4, 12), Color.Hex("#40e0e0"));
            r.FillRect(new RectF(screen.X - 4, y, 4, 12), Color.Hex("#40e0e0"));
        }
    }

    void DrawTank(IRenderer r, Tank tank, Commander player, bool active)
    {
        var p = tank.Pos;
        if (tank.Chute)
        {
            Art.DrawParachute(r, p, player.Color);
        }
        Art.DrawTank(r, p, tank.Angle, player.Color, player.Style);

        var health = Math.Clamp(tank.Health / tune.TankHealth, 0, 1);
        r.FillRect(new RectF(p.X - 16, p.Y - 30, 32, 4), Color.Black with { A = 160 });
        r.FillRect(new RectF(p.X - 16, p.Y - 30, 32 * health, 4), health > 0.5f ? Color.Green : health > 0.25f ? Color.Yellow : Color.Red);

        var name = r.MeasureText(player.Name, 14);
        r.DrawText(player.Name, new(p.X - name.X / 2 + 1, p.Y - 47), Color.Black with { A = 160 }, 14);
        r.DrawText(player.Name, new(p.X - name.X / 2, p.Y - 48), active ? Color.White : player.Color, 14);
        if (active)
        {
            var bob = MathF.Sin(time * 6) * 3;
            for (var i = 0; i < 6; i++)
            {
                r.FillRect(new RectF(p.X - 7 + i, p.Y - 64 + i + bob, 14 - i * 2, 1), Color.White);
            }
        }
    }

    /// <summary>The angle as players read it: 0 (flat) to 90 (straight up), whichever way the barrel faces.</summary>
    static string AngleText(float angle) => $"Angle {MathF.Round(angle <= 90 ? angle : 180 - angle):0}°";

    void DrawHud(IRenderer r)
    {
        r.FillRect(new RectF(0, 0, screen.X, 56), Color.Black with { A = 160 });
        if (Active() is { } active && phase != Phase.RoundOver)
        {
            var tank = active.Tank;
            var player = Player(tank.Seat);
            var weapon = match.Weapons[tank.Weapon];
            var count = weapon.Unlimited ? "unlimited" : $"x{player.Count(weapon)}";
            var max = MaxPower(tank);
            r.DrawText(player.Name, new(20, 14), player.Color, 26);
            r.DrawText(AngleText(tank.Angle), new(190, 18), Color.White, 22);
            r.DrawText($"Power {MathF.Round(tank.Power):0}", new(360, 8), Color.White, 22);
            r.DrawText(max < 1000 ? $"max {max:0}" : "max 1000", new(360, 34), max < 1000 ? Color.Hex("#ff9a9a") : Color.Gray, 14);
            r.DrawText($"{weapon.Name} ({count})", new(530, 18), Color.Hex(weapon.Color), 22);
            r.DrawText($"${player.Money}", new(830, 8), Color.Gold, 22);
            r.DrawText($"parachutes {player.Parachutes}", new(830, 34), player.Parachutes > 0 ? Color.White : Color.Gray, 14);
        }
        var arrow = wind switch
        {
            _ when match.Options.Wind == WindMode.None => "No wind",
            > 2 => $"Wind {MathF.Abs(wind):0} >>",
            < -2 => $"<< Wind {MathF.Abs(wind):0}",
            _ => "Calm",
        };
        r.DrawText(arrow, new(960, 18), Color.Hex("#bfe0ff"), 22);
        r.DrawText($"Round {match.Round}/{match.Rounds}", new(1150, 8), Color.Gray, 16);
        r.DrawText(edges switch
        {
            EdgeMode.Wrap => "Edges: wrap",
            EdgeMode.Rubber => "Edges: rubber",
            _ => "Edges: open",
        }, new(1150, 30), Color.Gray, 16);

        var message = quitTimer > 0 ? "Press back again to quit the match" : banner;
        if (message != "" && phase != Phase.RoundOver)
        {
            var size = r.MeasureText(message, 26);
            r.FillRect(new RectF((screen.X - size.X) / 2 - 12, 66, size.X + 24, size.Y + 12), Color.Black with { A = 120 });
            r.DrawText(message, new((screen.X - size.X) / 2, 72), Color.White, 26);
        }
    }

    void DrawRoundOver(IRenderer r)
    {
        var rows = match.Players.Count;
        var height = 120 + rows * 34;
        var top = 540 - height;
        r.FillRect(new RectF(screen.X / 2 - 360, top, 720, height + 90), Color.Black with { A = 225 });
        var title = r.MeasureText(banner, 34);
        r.DrawText(banner, new((screen.X - title.X) / 2, top + 20), Color.Gold, 34);
        r.DrawText("Player", new(screen.X / 2 - 320, top + 76), Color.Gray, 18);
        r.DrawText("Earned", new(screen.X / 2 - 60, top + 76), Color.Gray, 18);
        r.DrawText("Money", new(screen.X / 2 + 80, top + 76), Color.Gray, 18);
        r.DrawText("Wins", new(screen.X / 2 + 200, top + 76), Color.Gray, 18);
        r.DrawText("Kills", new(screen.X / 2 + 280, top + 76), Color.Gray, 18);
        for (var i = 0; i < rows; i++)
        {
            var player = match.Players[i];
            var y = top + 106 + i * 34;
            r.DrawText(player.Name, new(screen.X / 2 - 320, y), player.Color, 22);
            r.DrawText($"+${earned[i]}", new(screen.X / 2 - 60, y), Color.Green, 22);
            r.DrawText($"${player.Money}", new(screen.X / 2 + 80, y), Color.Gold, 22);
            r.DrawText($"{player.Wins}", new(screen.X / 2 + 210, y), Color.White, 22);
            r.DrawText($"{player.Kills}", new(screen.X / 2 + 290, y), Color.White, 22);
        }
    }
}
