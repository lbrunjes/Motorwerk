using System.Numerics;
using Motorwerk;

namespace Slash;

/// <summary>
/// A player and everything about them that changes from frame to frame. Warp is time left teleporting: beaming
/// in (arriving, or coming back after dying), when they're frozen and can't be hurt, or beaming out once Home.
/// Home means they have reached the exit teleporter: once beamed out they have left the level. Ouch is how long the hurt
/// animation plays after a hit, Recoil how long the gun's firing frames show, and Aim the way the gun points
/// (zero means straight ahead).
/// </summary>
record Hero(
    int Index,
    int Hp,
    int Kills = 0,
    int Deaths = 0,
    int Facing = 1,
    bool Ducking = false,
    bool Climbing = false,
    bool OnGround = false,
    float AirTime = 0,
    bool AirJumped = false,
    float ShootWait = 0,
    float MeleeWait = 0,
    float Slash = 0,
    float Hurt = 0,
    float Dead = 0,
    float Drop = 0,
    float Rapid = 0,
    float Spread = 0,
    float DoubleJump = 0,
    bool Home = false,
    float Ouch = 0,
    float Recoil = 0,
    Vector2 Aim = default,
    float Warp = 0);

/// <summary>Anything that moves with gravity and bumps into the level: its size and velocity.</summary>
record Body(Vector2 Size, Vector2 Velocity);

/// <summary>
/// A monster. Flash is how long it keeps playing its hurt animation; Busy is time left in a one-off animation
/// (a turret's shot, a patroller looking round before it turns).
/// </summary>
record Monster(char Kind, int Hp, int Facing = -1, float Timer = 0, bool OnGround = false, float Flash = 0, float Busy = 0);

/// <summary>A beaten monster playing its death animation for a moment before it disappears.</summary>
record Remains(float Left);

/// <summary>A bullet. Owner is the player who fired it, or -1 for a monster's. Fire is a drone's fireball.</summary>
record Bullet(Vector2 Velocity, int Owner, float Life = 2, bool Fire = false);

/// <summary>A barrel's explosion, centred on its Transform. Age is seconds since it went off.</summary>
record Blast(float Age);

record PowerUp(char Kind);

/// <summary>The scrolling view: X is its left edge in the level.</summary>
sealed class Camera
{
    public float X;
    public Vector2 Size;

    /// <summary>
    /// What's on screen, sideways only: it reaches well above and below the screen, so a monster falling down a pit
    /// keeps falling (and is removed) instead of freezing once it drops out of sight.
    /// </summary>
    public RectF View => new(X, -Size.Y, Size.X, Size.Y * 3);
}

/// <summary>
/// Playing one level. Reaching the exit moves on to the next level; after the last one, the end screen.
/// When <paramref name="editing"/> is set the level is being tested from the editor, and play goes back there.
/// </summary>
sealed class PlayScene(List<LevelData> levels, int index, int? editing, int[]? kills = null) : Scene(defaults: false)
{
    static readonly Vector2 Stand = new(26, 56), Duck = new(26, 34), BulletSize = new(10, 6), FireSize = new(18, 14);
    const float C = Level.Cell;

    readonly int[] totals = kills ?? new int[InputState.MaxPads]; // kills from earlier levels
    Level level = null!;
    Engine engine = null!;
    Scenery scenery = null!;
    Dictionary<char, SpriteSheet> sprites = null!;
    SpriteSheet[] heroSheets = null!;
    // crates and barrels that have been hit but not broken: hits left, and a flash that also stops one slash hitting twice
    readonly Dictionary<(int X, int Y), (int Hp, float Flash)> props = [];
    const float BlastSeconds = 0.45f;
    const float WarpSeconds = 0.5f; // as long as the warpin and warpout animations
    float mouseIdle = 99; // seconds since the mouse moved or was clicked: player 1 aims with it while it's in use
    Vector2 mouse;
    Tuning tune = null!;
    Vector2 screen;
    float time;
    float cleared = -1; // seconds since everyone reached the exit, or -1
    float wiped = -1; // seconds since every player in the level died at once (the level restarts), or -1
    const float WipeSeconds = 3.2f; // long enough for the sad riff
    float exitClock = -1; // once the first player is home: seconds left for the rest, or -1
    string banner = "";
    float bannerTime;
    float leaveAsk; // seconds left to press back again and leave the level; 0 = not asked
    const float LeaveSeconds = 3;

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#1b2838");
        this.engine = engine;
        tune = engine.Settings.Get("tuning", new Tuning());
        screen = engine.ScreenSize;
        level = new Level(levels[index]);
        scenery = new Scenery(level.Name, level.Theme);
        sprites = Art.LoadMonsters(engine);
        heroSheets = Art.LoadHeroes(engine);
        foreach (var (x, y, c) in level.Cells())
        {
            if (Tiles.IsMonster(c) || Tiles.IsPowerUp(c))
            {
                var (offset, size) = Shape(c);
                var at = new Transform(Level.CellPos(x, y) + offset);
                if (Tiles.IsMonster(c))
                {
                    World.Create(at, new Body(size, Vector2.Zero), new Monster(c, c == Tiles.Turret ? 3 : 2),
                        new Sprite(sprites[c], FlipX: true), new Animator(Art.RestingAnimation(c)));
                }
                else
                {
                    World.Create(at, new PowerUp(c));
                }
            }
        }
        World.Res<Camera>().Size = screen;
        World.Res<Camera>().X = Math.Clamp(level.StartPosition(Stand).X - screen.X / 3, 0, MathF.Max(0, level.Width - screen.X));
        banner = level.Name;
        bannerTime = 2.5f;
        Updates.AddRange([JoinPlayers, MoveHeroes, MoveMonsters, MoveBullets, Slashes, Pickups, Hazards, FollowCamera, CheckExit,
            Systems.Animate, ClearRemains, AgeProps]);
        Draws.AddRange([DrawWorld, DrawHud]);
    }

    /// <summary>Where a monster or power-up's hit box sits inside its tile, and its size (the sprites stand on the bottom middle of it).</summary>
    static (Vector2 Offset, Vector2 Size) Shape(char kind) => kind switch
    {
        Tiles.Turret => (new(4, C - 44), new(32, 44)),
        Tiles.Walker or Tiles.Patroller => (new(3, C - 30), new(34, 30)),
        Tiles.Flyer => (new(2, C - 28), new(36, 28)),
        _ => (new(7, 8), new(26, 26)),
    };

    static RectF Rect(Transform t, Body b) => new(t.Position, b.Size);

    IEnumerable<(Entity E, Hero H, Transform T, Body B)> LivingHeroes(World w) =>
        w.Query<Hero, Transform, Body>().Where(x => x.A.Dead <= 0 && !x.A.Home);

    /// <summary>Player 1 is always in (keyboard or pad 1); others join when their controller is connected.</summary>
    void JoinPlayers(World w, Frame f)
    {
        var joined = w.Query<Hero>().Select(h => h.A.Index).ToHashSet();
        for (var i = 0; i < InputState.MaxPads; i++)
        {
            if (joined.Contains(i) || (i > 0 && !f.Input.Pads[i].Connected))
            {
                continue;
            }
            w.Create(new Hero(i, tune.PlayerHp, Kills: totals[i], Warp: WarpSeconds), new Transform(SpawnPoint(w)), new Body(Stand, Vector2.Zero),
                new Sprite(heroSheets[i]), new Animator("warpin"));
            Sounds.Play(f.Engine, Sfx.TeleportIn, 0.7f);
        }
    }

    /// <summary>Next to the player furthest along, so a co-op team stays together; the start if nobody is alive.</summary>
    Vector2 SpawnPoint(World w) =>
        LivingHeroes(w).Where(x => x.H.OnGround).OrderByDescending(x => x.T.Position.X).Select(x => x.T.Position + new Vector2(0, x.B.Size.Y - Stand.Y))
            .DefaultIfEmpty(level.StartPosition(Stand)).First();

    static Hero Tick(Hero h, float dt) => h with
    {
        ShootWait = MathF.Max(0, h.ShootWait - dt),
        MeleeWait = MathF.Max(0, h.MeleeWait - dt),
        Slash = MathF.Max(0, h.Slash - dt),
        Hurt = MathF.Max(0, h.Hurt - dt),
        Drop = MathF.Max(0, h.Drop - dt),
        Rapid = MathF.Max(0, h.Rapid - dt),
        Spread = MathF.Max(0, h.Spread - dt),
        DoubleJump = MathF.Max(0, h.DoubleJump - dt),
        Ouch = MathF.Max(0, h.Ouch - dt),
        Recoil = MathF.Max(0, h.Recoil - dt),
    };

    /// <summary>
    /// Running, ducking, climbing, jumping, doors, aiming, and starting shots and slashes, for every player.
    /// Players aim with their pad's right stick; player 1 can also aim with the mouse while it's in use.
    /// Otherwise shots go straight ahead.
    /// </summary>
    void MoveHeroes(World w, Frame f)
    {
        var a = f.Engine.Actions;
        var dt = MathF.Min(f.Dt, 1 / 30f);
        time += f.Dt;
        bannerTime -= f.Dt;
        var input = f.Input;
        var clicked = input.MouseHeld(MouseButton.Left) || input.MouseHeld(MouseButton.Right);
        mouseIdle = input.MousePosition != input.PreviousMousePosition || clicked ? 0 : mouseIdle + f.Dt;
        mouse = input.MousePosition;
        foreach (var (e, hero, t) in w.Query<Hero, Transform>())
        {
            var i = hero.Index;
            var h = Tick(hero, dt);
            var body = w.Get<Body>(e);
            if (h.Dead > 0)
            {
                h = h with { Dead = wiped >= 0 ? h.Dead : h.Dead - dt }; // nobody comes back once everyone is down
                if (h.Dead <= 0)
                {
                    // beamed back in, with full health and a moment of safety
                    h = new Hero(i, tune.PlayerHp, h.Kills, h.Deaths, Hurt: 1.5f + WarpSeconds, Warp: WarpSeconds);
                    w.Set(e, t with { Position = SpawnPoint(w) });
                    w.Set(e, new Body(Stand, Vector2.Zero));
                    w.Set(e, new Animator("warpin"));
                    Sounds.Play(f.Engine, Sfx.TeleportIn, 0.7f);
                }
                w.Set(e, h);
                continue;
            }
            if (h.Warp > 0 || h.Home)
            {
                // teleporting: frozen while the beam plays. Once beamed out, they've left the level.
                w.Set(e, h with { Warp = MathF.Max(0, h.Warp - dt) });
                w.Set(e, body with { Velocity = Vector2.Zero });
                continue;
            }

            var dir = a.Direction(i, "left", "right", "up", "down");
            var moveX = MathF.Abs(dir.X) > 0.3f ? MathF.Sign(dir.X) : 0;
            var up = dir.Y < -0.5f;
            var down = dir.Y > 0.5f;
            var pos = t.Position;
            var rect = new RectF(pos, body.Size);
            var feet = new Vector2(rect.Center.X, rect.Y + rect.H + 2);
            var ladderBelow = level.At(feet) == Tiles.Ladder;
            var onLadder = level.OnLadder(rect);

            // ladders: up or down grabs one, walking off the side or reaching the top lets go.
            // On the ground only a mostly-vertical push grabs, so running past with a diagonal doesn't catch.
            var climbing = h.Climbing;
            var vertical = !h.OnGround || MathF.Abs(dir.Y) > MathF.Abs(dir.X);
            if (!climbing && vertical && ((up && onLadder) || (down && ladderBelow && h.OnGround)))
            {
                climbing = true;
                var column = MathF.Floor(rect.Center.X / C);
                pos = pos with { X = column * C + (C - body.Size.X) / 2 };
            }
            var topped = false;
            if (climbing && !onLadder && !(down && ladderBelow))
            {
                climbing = false;
                // climbed out of the top: stand on it rather than carrying on up and dropping back
                var topRow = (int)MathF.Floor((rect.Y + rect.H + 8) / C);
                var column = (int)MathF.Floor(rect.Center.X / C);
                if (level[column, topRow] == Tiles.Ladder && level.Platform(column, topRow))
                {
                    pos = pos with { Y = topRow * C - body.Size.Y };
                    topped = true;
                }
            }
            if (climbing && h.OnGround && moveX != 0)
            {
                climbing = false;
            }

            // ducking: hold down on the ground; stay down while there's no room to stand
            var standRoom = !level.SolidAt(new RectF(pos - new Vector2(0, Stand.Y - body.Size.Y), Stand));
            var ducking = (down && h.OnGround && !climbing && !ladderBelow) || (h.Ducking && !standRoom);
            var size = ducking ? Duck : Stand;
            pos += new Vector2(0, body.Size.Y - size.Y);

            var vel = body.Velocity;
            vel.X = climbing ? moveX * tune.ClimbSpeed * 0.6f : ducking ? 0 : moveX * tune.RunSpeed;
            vel.Y = climbing ? (up ? -1 : down ? 1 : 0) * tune.ClimbSpeed
                : topped ? tune.Gravity * dt
                : MathF.Min(vel.Y + tune.Gravity * dt, tune.MaxFall);

            var airTime = h.AirTime;
            var airJumped = h.AirJumped;
            var drop = h.Drop;
            if (a.Pressed("jump", i))
            {
                var onPlatform = h.OnGround && level.Platform((int)MathF.Floor(feet.X / C), (int)MathF.Floor(feet.Y / C));
                if (down && onPlatform)
                {
                    drop = 0.25f; // down + jump drops through a one-way floor
                }
                else if (h.OnGround || airTime < 0.1f || climbing)
                {
                    vel.Y = -tune.JumpSpeed;
                    climbing = false;
                    airTime = 1;
                    Sounds.Play(engine, Sfx.Jump, 0.6f);
                }
                else if (h.DoubleJump > 0 && !airJumped)
                {
                    vel.Y = -tune.JumpSpeed * 0.9f;
                    airJumped = true;
                    Sounds.Play(engine, Sfx.DoubleJump, 0.6f);
                }
            }
            if (a.Released("jump", i) && vel.Y < 0 && !climbing)
            {
                vel.Y *= 0.5f; // let go early for a little hop
            }

            var m = level.Move(pos, size, vel, dt, h.OnGround, drop > 0 || climbing);
            var cam = w.Res<Camera>();
            pos = m.Position with { X = MathF.Min(m.Position.X, cam.X + screen.X - size.X) };
            var facing = moveX != 0 ? (int)moveX : h.Facing;

            // doors: press up in front of one to come out of the next
            if (a.Pressed("up", i) && !climbing)
            {
                var (doorX, doorY) = level.Covered(new RectF(pos, size)).Where(c => level[c.X, c.Y] == Tiles.Door).DefaultIfEmpty((-1, -1)).First();
                if (doorX >= 0 && level.NextDoor(doorX, doorY) is { } next)
                {
                    pos = Level.CellPos(next.X, next.Y) + new Vector2((C - size.X) / 2, C - size.Y);
                    Sounds.Play(engine, Sfx.Door, 0.7f);
                }
            }

            // aiming: the right stick, else the mouse (player 1, while it's in use), else straight ahead.
            // The player turns to face where they aim.
            var shoulder = Shoulder(new RectF(pos, size), ducking);
            var stick = input.Pads[i].RightStick;
            var pointer = mouse + new Vector2(cam.X, 0) - shoulder;
            var aimed = stick.Length() > 0.35f ? Vector2.Normalize(stick)
                : i == 0 && mouseIdle < 4 && pointer.Length() > 4 ? Vector2.Normalize(pointer)
                : Vector2.Zero;
            facing = MathF.Abs(aimed.X) > 0.05f ? Math.Sign(aimed.X) : facing;
            var aim = aimed == Vector2.Zero ? new Vector2(facing, 0) : aimed;

            var shootWait = h.ShootWait;
            var recoil = h.Recoil;
            if (a.Held("shoot", i) && shootWait <= 0 && !climbing)
            {
                shootWait = h.Rapid > 0 ? tune.RapidCooldown : tune.ShootCooldown;
                recoil = 0.2f;
                Sounds.Play(engine, Sfx.Shoot, 0.5f);
                var muzzle = shoulder + aim * 30 - BulletSize / 2;
                foreach (var turn in h.Spread > 0 ? new[] { -0.22f, 0f, 0.22f } : [0f])
                {
                    var heading = Vector2.Transform(aim, Matrix3x2.CreateRotation(turn));
                    w.Create(new Transform(muzzle), new Bullet(heading * tune.BulletSpeed, i));
                }
            }

            var slash = h.Slash;
            var meleeWait = h.MeleeWait;
            if (a.Pressed("melee", i) && meleeWait <= 0)
            {
                slash = 0.18f;
                Sounds.Play(engine, Sfx.Slash, 0.7f);
                meleeWait = tune.MeleeCooldown;
            }

            w.Set(e, t with { Position = pos });
            w.Set(e, new Body(size, m.Velocity));
            w.Set(e, h with
            {
                Facing = facing,
                Ducking = ducking,
                Climbing = climbing,
                OnGround = m.OnGround,
                AirTime = m.OnGround ? 0 : airTime + dt,
                AirJumped = !m.OnGround && airJumped,
                Drop = drop,
                ShootWait = shootWait,
                Slash = slash,
                MeleeWait = meleeWait,
                Recoil = recoil,
                Aim = aimed,
            });
            var anim = h.Ouch > 0 ? "hurt"
                : slash > 0 ? "slash"
                : climbing ? "climb"
                : ducking ? "duck"
                : !m.OnGround ? (m.Velocity.Y < 0 ? "jump" : "fall")
                : moveX != 0 ? "run"
                : "idle";
            w.Set(e, w.Get<Animator>(e).Play(anim));
            w.Set(e, w.Get<Sprite>(e) with { FlipX = facing < 0 });
            if (pos.Y > level.Height + 60)
            {
                Hurt(w, e, fatal: true); // fell down a pit
            }
        }
    }

    /// <summary>Takes a heart (or all of them for a pit). A player who was just hurt can't be hurt again for a moment.</summary>
    void Hurt(World w, Entity e, bool fatal = false)
    {
        var h = w.Get<Hero>(e);
        if (h.Dead > 0 || h.Home || h.Warp > 0 || cleared >= 0 || (h.Hurt > 0 && !fatal))
        {
            return;
        }
        var hp = fatal ? 0 : h.Hp - 1;
        if (hp > 0)
        {
            w.Set(e, h with
            {
                Hp = hp,
                Hurt = 1.2f,
                Ouch = 0.3f,
            });
            w.Set(e, w.Get<Body>(e) with { Velocity = new(0, -320) });
            Sounds.Play(engine, Sfx.Hurt, 0.8f);
            return;
        }
        w.Set(e, new Hero(h.Index, 0, h.Kills, h.Deaths + 1, Dead: tune.RespawnSeconds));
        w.Set(e, w.Get<Animator>(e).Play("die"));
        Sounds.Play(engine, Sfx.Die, 0.8f);
    }

    /// <summary>Where the gun arm joins the body (it matches the hero sprite's shoulder, standing or ducking).</summary>
    static Vector2 Shoulder(RectF body, bool ducking) => new(body.Center.X, body.Y + body.H - (ducking ? 18 : 36));

    /// <summary>Damages the crate or barrel in a cell. A broken crate is just gone; a broken barrel explodes.</summary>
    void HitProp(World w, int x, int y, int damage, int by)
    {
        var tile = level[x, y];
        if (!Tiles.IsBreakable(tile))
        {
            return;
        }
        var hp = (props.TryGetValue((x, y), out var p) ? p.Hp : tile == Tiles.Barrel ? 1 : tune.CrateHp) - damage;
        if (hp > 0)
        {
            props[(x, y)] = (hp, 0.3f);
            Sounds.Play(engine, Sfx.Crate, 0.7f);
            return;
        }
        props.Remove((x, y));
        level.Set(x, y, Tiles.Empty);
        if (tile == Tiles.Crate)
        {
            Sounds.Play(engine, Sfx.Smash, 0.8f);
        }
        if (tile == Tiles.Barrel)
        {
            Explode(w, Level.CellPos(x, y) + new Vector2(C / 2, C / 2), by);
        }
    }

    /// <summary>
    /// A barrel going off. Everything within reach is hit: monsters on screen, players (a heart, unless they're
    /// safe), and crates and barrels, so barrels set each other off.
    /// </summary>
    void Explode(World w, Vector2 centre, int by)
    {
        w.Create(new Transform(centre), new Blast(0));
        Sounds.Play(engine, Sfx.Explode);
        var view = w.Res<Camera>().View;
        Func<RectF, bool> reached = box =>
            Vector2.Distance(new Vector2(Math.Clamp(centre.X, box.X, box.X + box.W), Math.Clamp(centre.Y, box.Y, box.Y + box.H)), centre) <= tune.BlastRadius;
        foreach (var (me, _, mt, mb) in w.Query<Monster, Transform, Body>())
        {
            if (reached(Rect(mt, mb)) && view.Overlaps(Rect(mt, mb)))
            {
                DamageMonster(w, me, tune.BlastDamage, by);
            }
        }
        foreach (var (he, _, ht, hb) in LivingHeroes(w).ToList())
        {
            if (reached(Rect(ht, hb)))
            {
                Hurt(w, he);
            }
        }
        var near = level.Covered(new RectF(centre - new Vector2(tune.BlastRadius), new Vector2(tune.BlastRadius * 2)))
            .Where(c => Tiles.IsBreakable(level[c.X, c.Y]) && reached(new RectF(Level.CellPos(c.X, c.Y), new(C, C)))).ToList();
        foreach (var (px, py) in near)
        {
            HitProp(w, px, py, tune.CrateHp, by);
        }
    }

    /// <summary>Fades the hit flash on crates and barrels, and clears away finished explosions.</summary>
    void AgeProps(World w, Frame f)
    {
        foreach (var key in props.Keys.ToList())
        {
            props[key] = props[key] with { Flash = props[key].Flash - f.Dt };
        }
        foreach (var (e, blast) in w.Query<Blast>())
        {
            if (blast.Age >= BlastSeconds)
            {
                w.Destroy(e);
                continue;
            }
            w.Set(e, blast with { Age = blast.Age + f.Dt });
        }
    }

    void DamageMonster(World w, Entity e, int damage, int by)
    {
        var mon = w.Get<Monster>(e);
        if (mon.Hp - damage > 0)
        {
            w.Set(e, mon with
            {
                Hp = mon.Hp - damage,
                Flash = 0.25f, // as long as the hurt animation
            });
            Sounds.Play(engine, Sfx.Hit, 0.6f);
            return;
        }
        w.Create(w.Get<Transform>(e), w.Get<Body>(e), w.Get<Sprite>(e), new Animator("die"), new Remains(0.7f));
        Sounds.Play(engine, Sfx.Kill, 0.7f);
        w.Destroy(e);
        foreach (var (he, h) in w.Query<Hero>().Where(x => x.A.Index == by))
        {
            w.Set(he, h with { Kills = h.Kills + 1 });
        }
    }

    /// <summary>
    /// Only monsters on screen do anything: off screen they are frozen, and can't be hurt either.
    /// Turrets stand still and fire at the nearest player every few seconds. Drones fly at players and breathe fire. Walkers march until they hit a wall,
    /// and fall off edges; patrollers turn round at edges instead.
    /// </summary>
    void MoveMonsters(World w, Frame f)
    {
        const float TurnSeconds = 0.65f; // as long as the patroller's turn animation
        var dt = MathF.Min(f.Dt, 1 / 30f);
        var heroes = LivingHeroes(w).ToList();
        var view = w.Res<Camera>().View;
        foreach (var (e, mon, t) in w.Query<Monster, Transform>())
        {
            var body = w.Get<Body>(e);
            if (!view.Overlaps(Rect(t, body)))
            {
                continue; // off screen: frozen until the camera reaches it (no walking, no shooting)
            }
            var flash = MathF.Max(0, mon.Flash - dt);
            var busy = MathF.Max(0, mon.Busy - dt);
            if (mon.Kind == Tiles.Turret)
            {
                var nearest = heroes.OrderBy(x => MathF.Abs(x.T.Position.X - t.Position.X)).Select(x => (float?)x.T.Position.X).FirstOrDefault();
                var facing = nearest is not float px ? mon.Facing : px < t.Position.X ? -1 : 1;
                var timer = mon.Timer + dt;
                if (timer >= tune.TurretSeconds)
                {
                    timer = 0;
                    busy = 0.4f; // the shoot animation: recoil, flash and smoke
                    var barrel = t.Position + new Vector2(facing > 0 ? body.Size.X : -BulletSize.X, 3);
                    w.Create(new Transform(barrel), new Bullet(new Vector2(facing * tune.MonsterBulletSpeed, 0), -1, Life: 5));
                    Sounds.Play(engine, Sfx.Turret, 0.5f);
                }
                w.Set(e, mon with
                {
                    Facing = facing,
                    Timer = timer,
                    Flash = flash,
                    Busy = busy,
                });
                w.Set(e, w.Get<Animator>(e).Play(flash > 0 ? "hurt" : busy > 0 ? "shoot" : "idle"));
                w.Set(e, w.Get<Sprite>(e) with { FlipX = facing < 0 });
                continue;
            }

            if (mon.Kind == Tiles.Flyer)
            {
                // Drones ignore gravity: they hover in front of and above the nearest player (staying on the side
                // they're on), fly through one-way floors, and breathe a fireball at the player every few seconds.
                var me = Rect(t, body).Center;
                var prey = heroes.OrderBy(x => Vector2.DistanceSquared(Rect(x.T, x.B).Center, me)).Select(x => (Vector2?)Rect(x.T, x.B).Center).FirstOrDefault();
                var facing = prey is Vector2 seen ? (seen.X < me.X ? -1 : 1) : mon.Facing;
                var heading = Vector2.Zero;
                var timer = mon.Timer;
                if (prey is Vector2 target)
                {
                    var side = me.X < target.X ? -1 : 1;
                    var spot = new Vector2(target.X + side * 170, MathF.Max(70, target.Y - 110));
                    var toSpot = spot - me;
                    heading = toSpot.Length() > 4 ? Vector2.Normalize(toSpot) * MathF.Min(tune.DroneSpeed, toSpot.Length() * 3) : Vector2.Zero;
                    timer += dt;
                    if (timer >= tune.DroneFireSeconds && Vector2.Distance(target, me) < tune.DroneRange)
                    {
                        timer = 0;
                        busy = 0.4f; // the shoot animation: fire out of its face
                        var nozzle = new Vector2(facing > 0 ? t.Position.X + body.Size.X : t.Position.X - FireSize.X, t.Position.Y + 12 - FireSize.Y / 2);
                        var aim = Vector2.Normalize(target - nozzle - FireSize / 2);
                        w.Create(new Transform(nozzle), new Bullet(aim * tune.FireSpeed, -1, Life: 4, Fire: true));
                        Sounds.Play(engine, Sfx.Fire, 0.6f);
                    }
                }
                var flight = level.Move(t.Position, body.Size, heading, dt, wasOnGround: false, dropThrough: true);
                w.Set(e, t with { Position = flight.Position });
                w.Set(e, mon with
                {
                    Facing = facing,
                    Timer = timer,
                    Flash = flash,
                    Busy = busy,
                });
                w.Set(e, w.Get<Animator>(e).Play(flash > 0 ? "hurt" : busy > 0 ? "shoot" : "fly"));
                w.Set(e, w.Get<Sprite>(e) with { FlipX = facing < 0 });
                continue;
            }

            // Patrollers move in little hops, resting between them. Before each hop they check there's ground just
            // ahead and where they'll land; if not (or at a wall) they stop, look round, and go back the other way.
            var dir = mon.Facing;
            if (mon.Busy > 0 && busy <= 0)
            {
                dir = -dir;
            }
            var patroller = mon.Kind == Tiles.Patroller;
            var rest = mon.Timer; // patrollers: time left before the next hop
            var hopped = false;
            if (patroller && mon.OnGround && busy <= 0)
            {
                rest -= dt;
                if (rest <= 0)
                {
                    var front = dir > 0 ? t.Position.X + body.Size.X + 2 : t.Position.X - 2;
                    var feetY = t.Position.Y + body.Size.Y;
                    var reach = tune.PatrolSpeed * 2 * tune.PatrolHop / tune.Gravity; // how far one hop goes
                    hopped = level.Supports(new(front, feetY)) && level.Supports(new(front + dir * reach, feetY));
                    busy = hopped ? 0 : TurnSeconds;
                }
            }
            var airborne = patroller && (hopped || !mon.OnGround);
            var speed = busy > 0 ? 0 : patroller ? (airborne ? tune.PatrolSpeed : 0) : tune.WalkerSpeed;
            var fall = hopped ? -tune.PatrolHop : MathF.Min(body.Velocity.Y + tune.Gravity * dt, tune.MaxFall);
            var vel = new Vector2(dir * speed, fall);
            var m = level.Move(t.Position, body.Size, vel, dt, mon.OnGround, dropThrough: false);
            if (m.Position.Y > level.Height + 60)
            {
                w.Destroy(e); // walked off a cliff
                continue;
            }
            if (m.HitWall && patroller)
            {
                busy = TurnSeconds;
            }
            if (patroller && m.OnGround && !mon.OnGround)
            {
                rest = tune.PatrolRest; // just landed
            }
            else if (m.HitWall)
            {
                dir = -dir;
            }
            var falling = !m.OnGround && m.Velocity.Y > 200;
            w.Set(e, t with { Position = m.Position });
            w.Set(e, body with { Velocity = m.Velocity });
            w.Set(e, mon with
            {
                Facing = dir,
                OnGround = m.OnGround,
                Flash = flash,
                Busy = busy,
                Timer = rest,
            });
            var animator = w.Get<Animator>(e);
            if (!patroller)
            {
                w.Set(e, animator.Play(flash > 0 ? "hurt" : falling ? "fall" : "walk"));
            }
            else if (flash > 0 || busy > 0)
            {
                w.Set(e, animator.Play(flash > 0 ? "hurt" : "turn"));
            }
            else if (hopped || animator.Current != "hop")
            {
                // each hop plays the animation from the launch; otherwise it holds the squashed landing frame
                w.Set(e, new Animator("hop", hopped ? 0 : 10));
            }
            w.Set(e, w.Get<Sprite>(e) with { FlipX = dir < 0 });
        }
    }

    /// <summary>Beaten monsters vanish once their death animation has played.</summary>
    void ClearRemains(World w, Frame f)
    {
        foreach (var (e, remains) in w.Query<Remains>())
        {
            if (remains.Left - f.Dt <= 0)
            {
                w.Destroy(e);
                continue;
            }
            w.Set(e, remains with { Left = remains.Left - f.Dt });
        }
    }

    void MoveBullets(World w, Frame f)
    {
        var view = w.Res<Camera>().View;
        var margin = tune.BulletCullTiles * C;
        var reach = new RectF(view.X - margin, view.Y, view.W + margin * 2, view.H); // players' bullets go this far
        foreach (var (e, b, t) in w.Query<Bullet, Transform>())
        {
            var pos = t.Position + b.Velocity * f.Dt;
            var rect = new RectF(pos, b.Fire ? FireSize : BulletSize);
            var gone = b.Owner >= 0 && !reach.Overlaps(rect);
            if (gone || b.Life <= 0 || level.SolidAt(rect) || pos.Y > level.Height || pos.Y < -C)
            {
                w.Destroy(e);
                // a player's bullet chips at the first crate or barrel it hits
                var chipped = b.Owner >= 0 && !gone ? level.Covered(rect).Where(c => Tiles.IsBreakable(level[c.X, c.Y])).Take(1).ToList() : [];
                foreach (var (px, py) in chipped)
                {
                    HitProp(w, px, py, 1, b.Owner);
                }
                continue;
            }
            w.Set(e, t with { Position = pos });
            w.Set(e, b with { Life = b.Life - f.Dt });
            if (b.Owner >= 0)
            {
                // monsters off screen can't be hurt: the bullet flies past them
                var hit = w.Query<Monster, Transform, Body>().FirstOrDefault(m => Rect(m.B, m.C).Overlaps(rect) && view.Overlaps(Rect(m.B, m.C)));
                if (hit.A is not null)
                {
                    DamageMonster(w, hit.Entity, 1, b.Owner);
                    w.Destroy(e);
                }
            }
            else
            {
                var hit = LivingHeroes(w).FirstOrDefault(x => Rect(x.T, x.B).Overlaps(rect));
                if (hit.H is not null)
                {
                    Hurt(w, hit.E);
                    w.Destroy(e);
                }
            }
        }
    }

    /// <summary>A slash hits every on-screen monster in front of the player (twice as hard as a bullet) and swats monster bullets away.</summary>
    void Slashes(World w, Frame f)
    {
        var view = w.Res<Camera>().View;
        foreach (var (_, h, t, b) in LivingHeroes(w).Where(x => x.H.Slash > 0))
        {
            var reach = new RectF(t.Position.X + (h.Facing > 0 ? b.Size.X : -42), t.Position.Y - 4, 42, b.Size.Y + 8);
            foreach (var (me, mon, mt, mb) in w.Query<Monster, Transform, Body>())
            {
                if (mon.Flash <= 0 && reach.Overlaps(Rect(mt, mb)) && view.Overlaps(Rect(mt, mb)))
                {
                    DamageMonster(w, me, 2, h.Index);
                }
            }
            var struck = level.Covered(reach).Where(c => Tiles.IsBreakable(level[c.X, c.Y])
                && !(props.TryGetValue(c, out var p) && p.Flash > 0)).ToList();
            foreach (var (px, py) in struck)
            {
                HitProp(w, px, py, 2, h.Index);
            }
            foreach (var (be, bullet, bt) in w.Query<Bullet, Transform>())
            {
                if (bullet.Owner < 0 && reach.Overlaps(new RectF(bt.Position, bullet.Fire ? FireSize : BulletSize)))
                {
                    w.Destroy(be);
                }
            }
        }
    }

    void Pickups(World w, Frame f)
    {
        foreach (var (e, h, t, b) in LivingHeroes(w))
        {
            foreach (var (pe, power, pt) in w.Query<PowerUp, Transform>())
            {
                if (!Rect(t, b).Overlaps(new RectF(pt.Position, new(26, 26))))
                {
                    continue;
                }
                w.Destroy(pe);
                Sounds.Play(engine, Sfx.Pickup, 0.7f);
                var now = w.Get<Hero>(e);
                w.Set(e, power.Kind switch
                {
                    Tiles.Heart => now with { Hp = Math.Min(now.Hp + 1, tune.PlayerHp + 2) },
                    Tiles.Rapid => now with { Rapid = tune.PowerSeconds },
                    Tiles.Spread => now with { Spread = tune.PowerSeconds },
                    _ => now with { DoubleJump = tune.PowerSeconds },
                });
            }
        }
    }

    /// <summary>Spikes and touching a monster both cost a heart (monsters off screen are frozen and harmless).</summary>
    void Hazards(World w, Frame f)
    {
        var view = w.Res<Camera>().View;
        foreach (var (e, h, t, b) in LivingHeroes(w))
        {
            var rect = Rect(t, b);
            var spiked = level.Covered(rect).Any(c => level[c.X, c.Y] == Tiles.Spikes
                && rect.Overlaps(new RectF(Level.CellPos(c.X, c.Y) + new Vector2(0, C - 18), new(C, 18))));
            var bitten = w.Query<Monster, Transform, Body>().Any(m => Rect(m.B, m.C).Overlaps(rect) && view.Overlaps(Rect(m.B, m.C)));
            if (spiked || bitten)
            {
                Hurt(w, e);
            }
        }
    }

    /// <summary>
    /// The camera scrolls to keep the team in the middle, never letting the player furthest right leave the screen.
    /// Anyone left behind off the left edge is brought up to the leader.
    /// </summary>
    void FollowCamera(World w, Frame f)
    {
        var heroes = LivingHeroes(w).ToList();
        if (heroes.Count == 0)
        {
            return;
        }
        var cam = w.Res<Camera>();
        var (min, max) = (heroes.Min(x => x.T.Position.X), heroes.Max(x => x.T.Position.X + x.B.Size.X));
        var target = MathF.Max((min + max) / 2 - screen.X / 2, max + 120 - screen.X);
        cam.X += (target - cam.X) * MathF.Min(1, f.Dt * 6);
        cam.X = Math.Clamp(MathF.Max(cam.X, max + 40 - screen.X), 0, MathF.Max(0, level.Width - screen.X));
        var leader = heroes.MaxBy(x => x.T.Position.X);
        foreach (var (e, _, t, b) in heroes.Where(x => x.T.Position.X + x.B.Size.X < cam.X))
        {
            w.Set(e, t with { Position = leader.T.Position + new Vector2(0, leader.B.Size.Y - b.Size.Y) });
        }
    }

    void CheckExit(World w, Frame f)
    {
        var engine = f.Engine;
        leaveAsk = MathF.Max(0, leaveAsk - f.Dt);
        if (engine.Actions.PressedByAnyone("back"))
        {
            // B sits right next to A on a pad, so the first press only asks (but testing from the editor leaves at once).
            if (editing is not null || leaveAsk > 0)
            {
                Leave(engine);
                return;
            }
            leaveAsk = LeaveSeconds;
        }
        if (wiped >= 0)
        {
            wiped += f.Dt;
            if (wiped >= WipeSeconds)
            {
                // the same level from the top, with the kills from earlier levels but none from this attempt
                SlashGame.Go(engine, "play", () => new PlayScene(levels, index, editing, totals));
            }
            return;
        }
        var everyone = w.Query<Hero>().Select(x => x.A).ToList();
        if (cleared < 0 && everyone.Count > 0 && everyone.All(h => h.Dead > 0))
        {
            wiped = 0;
            banner = "WIPED OUT";
            bannerTime = WipeSeconds;
            Sounds.Play(engine, Sfx.Wipeout, 0.9f);
            return;
        }
        if (cleared < 0)
        {
            // Players who step onto the exit teleporter beam out of the level, home and safe. The level is clear
            // when everyone is home, or when the clock that starts with the first one home runs out.
            foreach (var (e, h, t, b) in LivingHeroes(w).Where(x => level.Touches(Rect(x.T, x.B), Tiles.Exit)).ToList())
            {
                var (padX, padY) = level.Covered(Rect(t, b)).First(c => level[c.X, c.Y] == Tiles.Exit);
                w.Set(e, h with
                {
                    Home = true,
                    Warp = WarpSeconds,
                    Ducking = false,
                    Climbing = false,
                });
                w.Set(e, t with { Position = Level.CellPos(padX, padY) + new Vector2((C - Stand.X) / 2, C - Stand.Y) });
                w.Set(e, new Body(Stand, Vector2.Zero));
                w.Set(e, w.Get<Animator>(e).Play("warpout"));
                w.Set(e, w.Get<Sprite>(e) with { FlipX = false });
                banner = $"P{h.Index + 1} teleported out!";
                Sounds.Play(engine, Sfx.TeleportOut, 0.8f);
                bannerTime = 1.5f;
                exitClock = exitClock < 0 ? tune.ExitCountdown : exitClock;
            }
            if (exitClock >= 0)
            {
                exitClock -= f.Dt;
            }
            var heroes = w.Query<Hero>().Select(x => x.A).ToList();
            if (heroes.Count > 0 && (heroes.All(h => h.Home) || (exitClock >= 0 && exitClock <= 0)))
            {
                cleared = 0;
                banner = "LEVEL CLEAR!";
                Sounds.Play(engine, Sfx.Clear, 0.8f);
                bannerTime = 2;
            }
            return;
        }
        cleared += f.Dt;
        if (cleared < 2)
        {
            return;
        }
        var score = (int[])totals.Clone();
        foreach (var (_, h) in w.Query<Hero>())
        {
            score[h.Index] = h.Kills;
        }
        if (editing is not null || index + 1 >= levels.Count)
        {
            Leave(engine, won: true, score);
            return;
        }
        SlashGame.Go(engine, "play", () => new PlayScene(levels, index + 1, null, score));
    }

    void Leave(Engine engine, bool won = false, int[]? score = null)
    {
        if (editing is int edit)
        {
            SlashGame.Go(engine, "editor", () => new EditorScene(edit));
            return;
        }
        if (!won)
        {
            engine.Scenes.Switch("title");
            return;
        }
        var players = World.Query<Hero>().Select(x => x.A.Index).Order().ToList();
        SlashGame.Go(engine, "end", () => new EndScene(players.Select(p => (p, score![p])).ToList()));
    }

    void DrawWorld(World w, IRenderer r)
    {
        var cam = new Vector2(w.Res<Camera>().X, 0);
        scenery.Draw(r, cam.X, screen);
        var first = (int)MathF.Floor(cam.X / C);
        var visible = Enumerable.Range(first - 1, (int)(screen.X / C) + 3).SelectMany(x => Enumerable.Range(0, Level.Rows).Select(y => (x, y))).ToList();
        // doors, the exit and the start stick up above their tile, so draw them first
        foreach (var behind in new[] { true, false })
        {
            foreach (var (x, y) in visible)
            {
                var tile = level[x, y];
                if (x < 0 || x >= level.Cols || Tiles.IsMonster(tile) || Tiles.IsPowerUp(tile) || (tile is Tiles.Door or Tiles.Exit or Tiles.Start) != behind)
                {
                    continue;
                }
                Art.Tile(r, tile, Level.CellPos(x, y) - cam, time);
            }
        }
        // cracks on damaged crates, and a white flash on anything just hit
        foreach (var ((px, py), (hp, flash)) in props)
        {
            var at = Level.CellPos(px, py) - cam;
            for (var crack = 0; crack < Math.Min(3, tune.CrateHp - hp); crack++)
            {
                r.FillRect(new RectF(at + new Vector2(10 + crack * 9, 6 + crack * 7), new(3, 14)), Color.Hex("#3a2410"));
                r.FillRect(new RectF(at + new Vector2(13 + crack * 9, 18 + crack * 7), new(3, 10)), Color.Hex("#3a2410"));
            }
            if (flash > 0.15f)
            {
                r.FillRect(new RectF(at, new(C, C)), Color.White with { A = 140 });
            }
        }
        foreach (var (_, power, t) in w.Query<PowerUp, Transform>())
        {
            Art.PowerUp(r, power.Kind, t.Position - Shape(power.Kind).Offset - cam, time);
        }
        foreach (var (e, sprite, t) in w.Query<Sprite, Transform>().Where(x => !w.Has<Hero>(x.Entity)))
        {
            Art.Sprite(r, sprite.Sheet, sprite.Frame, new RectF(t.Position - cam, w.Get<Body>(e).Size), sprite.FlipX);
        }
        foreach (var (e, h, t, b) in w.Query<Hero, Transform, Body>().OrderByDescending(x => x.A.Index))
        {
            var sprite = w.Get<Sprite>(e);
            var feet = new RectF(t.Position - cam, b.Size);
            if (h.Dead > 0)
            {
                Art.Sprite(r, sprite.Sheet, sprite.Frame, feet, sprite.FlipX); // the death animation, then a fading ghost
                continue;
            }
            if (h.Warp > 0 || h.Home)
            {
                // beaming in or out; once beamed out there's nothing left to draw
                if (h.Warp > 0)
                {
                    Art.Sprite(r, sprite.Sheet, sprite.Frame, feet, sprite.FlipX);
                }
                continue;
            }
            var blink = h.Hurt > 0 && h.Ouch <= 0 && (int)(time * 15) % 2 == 0;
            if (blink)
            {
                continue;
            }
            Art.Sprite(r, sprite.Sheet, sprite.Frame, feet, sprite.FlipX);
            if (!h.Climbing && h.Slash <= 0)
            {
                // The gun and arm, turned to the aim around the shoulder. Facing left, the art is mirrored and
                // turned from pointing left instead, so the gun is never drawn upside down.
                var aim = h.Aim == Vector2.Zero ? new Vector2(h.Facing, 0) : h.Aim;
                var left = aim.X < 0;
                var angle = MathF.Atan2(left ? -aim.Y : aim.Y, left ? -aim.X : aim.X) * 180 / MathF.PI;
                var shot = h.Recoil > 0 ? 1 + Math.Min(3, (int)((0.2f - h.Recoil) / 0.05f)) : 0;
                var frames = sprite.Sheet.Animations.TryGetValue("gun", out var gun) ? gun.Frames : [0];
                var source = sprite.Sheet.Frames[frames[Math.Min(shot, frames.Length - 1)] % sprite.Sheet.Frames.Count];
                var size = source.Size * Art.SpriteScale;
                var pivot = Shoulder(feet, h.Ducking);
                r.DrawTexture(sprite.Sheet.Texture, source, new RectF(pivot - size / 2, size), angle, left);
            }
        }
        foreach (var (_, bullet, t) in w.Query<Bullet, Transform>())
        {
            if (bullet.Fire)
            {
                // a flickering fireball: red outside, orange, then a yellow core
                var flicker = (int)(time * 24) % 2;
                var at = t.Position - cam;
                r.FillRect(new RectF(at - new Vector2(flicker), FireSize + new Vector2(flicker * 2)), Color.Hex("#e6461e"));
                r.FillRect(new RectF(at + new Vector2(3, 3), new(12, 8)), Color.Hex("#ff9628"));
                r.FillRect(new RectF(at + new Vector2(6, 5), new(6, 4)), Color.Hex("#ffec8c"));
                continue;
            }
            var upright = MathF.Abs(bullet.Velocity.Y) > MathF.Abs(bullet.Velocity.X); // shots fired up or down stand on end
            var drawn = upright ? new Vector2(BulletSize.Y, BulletSize.X) : BulletSize;
            r.FillRect(new RectF(t.Position - cam, drawn), bullet.Owner < 0 ? Color.Hex("#ff6060") : Color.Hex("#fff3a0"));
        }

        // explosions: chunky pixel discs, a growing orange ball round a yellow one round a white-hot core, fading out
        foreach (var (_, blast, t) in w.Query<Blast, Transform>())
        {
            var k = blast.Age / BlastSeconds;
            var centre = t.Position - cam;
            var alpha = (byte)(255 * (1 - k * k));
            var rings = new[]
            {
                (tune.BlastRadius * (0.5f + 0.5f * k), Color.Hex("#e6461e")),
                (tune.BlastRadius * (0.35f + 0.35f * k), Color.Hex("#ff9628")),
                (tune.BlastRadius * (0.25f + 0.1f * k), Color.Hex("#ffec8c")),
                (tune.BlastRadius * 0.2f * (1 - k), Color.White),
            };
            foreach (var (radius, color) in rings)
            {
                for (var dy = -radius; dy < radius; dy += 6)
                {
                    var middle = dy + 3;
                    var half = MathF.Floor(MathF.Sqrt(MathF.Max(0, radius * radius - middle * middle)) / 6) * 6;
                    r.FillRect(new RectF(centre.X - half, centre.Y + dy, half * 2, 6), color with { A = alpha });
                }
            }
        }
    }

    void DrawHud(World w, IRenderer r)
    {
        if (mouseIdle < 4 && w.Query<Hero>().Any(x => x.A.Index == 0 && x.A.Dead <= 0))
        {
            // player 1's crosshair while they aim with the mouse
            var color = SlashGame.PlayerColors[0];
            r.FillRect(new RectF(mouse.X - 10, mouse.Y - 1, 7, 2), color);
            r.FillRect(new RectF(mouse.X + 3, mouse.Y - 1, 7, 2), color);
            r.FillRect(new RectF(mouse.X - 1, mouse.Y - 10, 2, 7), color);
            r.FillRect(new RectF(mouse.X - 1, mouse.Y + 3, 2, 7), color);
        }
        r.FillRect(new RectF(0, 0, screen.X, 34), new Color(0, 0, 0, 140));
        var x = 12f;
        foreach (var (_, h) in w.Query<Hero>().OrderBy(q => q.A.Index))
        {
            var color = SlashGame.PlayerColors[h.Index];
            r.DrawText($"P{h.Index + 1}", new(x, 8), color, 18);
            for (var i = 0; i < h.Hp; i++)
            {
                r.FillRect(new RectF(x + 34 + i * 14, 12, 10, 10), Color.Hex("#ff4d6d"));
            }
            var powers = string.Concat(h.Rapid > 0 ? "R" : "", h.Spread > 0 ? "S" : "", h.DoubleJump > 0 ? "J" : "");
            var status = (h.Dead > 0 ? "..." : $"{h.Kills}" + (powers.Length > 0 ? $" {powers}" : "")) + (h.Home ? " SAFE" : "");
            r.DrawText(status, new(x + 36 + Math.Max(h.Hp, 1) * 14, 8), h.Home ? Color.Gold : Color.White, 18);
            x += 150;
        }
        var name = editing is null ? $"{index + 1}/{levels.Count} {level.Name}" : $"TESTING {level.Name}  (Esc: back to editor)";
        r.DrawText(name, new(screen.X - r.MeasureText(name, 18).X - 12, 8), Color.Gray, 18);
        if (exitClock > 0 && cleared < 0)
        {
            var hurry = $"Everyone to the exit!  {MathF.Ceiling(exitClock)}";
            r.DrawText(hurry, new((screen.X - r.MeasureText(hurry, 26).X) / 2, 48), Color.Gold, 26);
        }
        if (bannerTime > 0)
        {
            var size = r.MeasureText(banner, 56);
            r.DrawText(banner, new((screen.X - size.X) / 2 + 3, 243), Color.Black, 56);
            r.DrawText(banner, new((screen.X - size.X) / 2, 240), cleared >= 0 ? Art.ExitColor : Color.Gold, 56);
        }
        if (leaveAsk > 0)
        {
            var ask = "Press {back} again to leave the level";
            var size = Icons.MeasureText(engine, ask, 30);
            var at = new Vector2((screen.X - size.X) / 2, 340);
            r.FillRect(new RectF(at.X - 20, at.Y - 14, size.X + 40, size.Y + 28), Color.Hex("#0c1018"));
            Icons.DrawText(w, r, ask, at, Color.White, 30);
        }
    }
}
