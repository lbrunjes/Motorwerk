using System.Numerics;
using Motorwerk;

namespace Barrage;

/// <summary>Helpers every menu uses: centred text, and "press back twice to leave".</summary>
static class Menu
{
    public static Entity Centered(Scene scene, Engine engine, string text, float y, Color color, float size) =>
        scene.World.Create(new Transform(new((engine.ScreenSize.X - Icons.MeasureText(engine, text, size).X) / 2, y)), new Label(text, color, size));

    public static Entity CenteredButton(Scene scene, Engine engine, string text, float y, Action<Engine> click, float width = 340) =>
        scene.World.Create(new Transform(new((engine.ScreenSize.X - width) / 2, y)), new Button(text, new(width, 52), e =>
        {
            Sounds.Play(e, Sfx.Click, 0.6f);
            click(e);
        }));

    /// <summary>Adds an update that leaves for the title screen when back is pressed twice within two seconds.</summary>
    public static void BackTwiceToTitle(Scene scene, Engine engine, float y)
    {
        var timer = 0f;
        var warning = Centered(scene, engine, "", y, Color.Gray, 18);
        scene.Updates.Add((w, f) =>
        {
            timer = Math.Max(0, timer - f.Dt);
            if (f.Engine.Actions.PressedByAnyone("back") && !w.Res<UiState>().ListOpen)
            {
                if (timer > 0)
                {
                    f.Engine.Scenes.Switch("title");
                    return;
                }
                timer = 2;
            }
            var text = timer > 0 ? "Press {back} again to leave the match" : "";
            var size = Icons.MeasureText(f.Engine, text, 18);
            w.Set(warning, new Label(text, Color.Gray, 18));
            w.Set(warning, new Transform(new((f.Engine.ScreenSize.X - size.X) / 2, y)));
        });
    }
}

/// <summary>The title screen: two big tanks on a hillside take turns lobbing shells at each other behind the menu.</summary>
sealed class TitleScene : Scene
{
    const float TankScale = 3;
    const float Gravity = 500;

    readonly Random random = new();
    readonly List<Vector2> trail = [];
    Noise hills;
    (float X, Color Color, TankStyle Style)[] tanks = [];
    Vector2? shell;
    Vector2 velocity;
    int shooter;
    float nextShot = 1.5f;
    (Vector2 Pos, float Age)? blast;
    float time;

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#1d2b4a");
        var screen = engine.ScreenSize;
        var sky = Sky.Generate(random.Next(), screen);
        hills = new Noise(random.Next());
        var styles = Enum.GetValues<TankStyle>();
        tanks = [(150, BarrageGame.PlayerColors[0], styles[random.Next(styles.Length)]),
            (screen.X - 150, BarrageGame.PlayerColors[1], styles[random.Next(styles.Length)])];

        Updates.Add(Animate);
        Draws.Insert(0, (_, r) =>
        {
            sky.Draw(r);
            foreach (var point in trail)
            {
                r.FillRect(new RectF(point - new Vector2(2), new(4, 4)), tanks[shooter].Color with { A = 200 });
            }
            if (shell is { } s)
            {
                r.FillRect(new RectF(s - new Vector2(5), new(10, 10)), Color.White);
            }
            r.FillRect(new RectF(240, 50, 800, 560), Color.Black with { A = 150 });
            if (blast is { } b)
            {
                var alpha = (byte)(230 * (1 - b.Age / 0.6f));
                Art.Disc(r, b.Pos, 44 * (0.4f + 0.6f * Math.Min(1, b.Age / 0.15f)), Color.Hex("#ff9a3c") with { A = alpha });
            }
            for (var x = 0f; x < screen.X; x += 4)
            {
                var top = Ground(x);
                r.FillRect(new RectF(x, top, 4, screen.Y - top), Color.Hex("#6b4a2b"));
                r.FillRect(new RectF(x, top, 4, 6), Color.Hex("#4caf50"));
            }
            for (var i = 0; i < tanks.Length; i++)
            {
                Art.DrawTank(r, new(tanks[i].X, Ground(tanks[i].X)), BarrelAngle(i), tanks[i].Color, tanks[i].Style, TankScale);
            }
        });

        Menu.Centered(this, engine, BarrageGame.Title, 90, Color.Hex("#ff9a3c"), 96);
        Menu.Centered(this, engine, "Take me to funky bomb", 204, Color.Gray, 22);

        var play = Menu.CenteredButton(this, engine, "Play", 280, e => e.Scenes.Switch("setup"));
        Menu.CenteredButton(this, engine, "Quit", 344, e => e.Quit());
        World.Res<UiState>().Focused = play;

        Menu.Centered(this, engine, "Aim: {aim_left} {aim_right}    Power: {power_up} {power_down}    Weapon: {weapon_prev} {weapon_next}", 440, Color.White, 20);
        Menu.Centered(this, engine, "Fire: hold {fire_left} + {fire_right}", 476, Color.White, 20);
        Menu.Centered(this, engine, "Keyboard: arrows aim and set power, Q / E weapon, Space fires.", 528, Color.Gray, 18);
        Menu.Centered(this, engine, "Each player uses their own controller; with only one, pass it around.", 556, Color.Gray, 18);

        Updates.Add((w, f) =>
        {
            if (f.Engine.Actions.PressedByAnyone("back"))
            {
                f.Engine.Quit();
            }
        });
    }

    float Ground(float x) => 660 + hills.Sample(x / 260, 0.3f) * 18;

    /// <summary>Each tank's barrel sways gently while it waits; the right-hand one faces left.</summary>
    float BarrelAngle(int i)
    {
        var sway = 50 + MathF.Sin(time * 0.7f + i * 2) * 10;
        return i == 0 ? sway : 180 - sway;
    }

    void Animate(World w, Frame f)
    {
        time += f.Dt;
        if (blast is { } b)
        {
            blast = b.Age + f.Dt > 0.6f ? null : (b.Pos, b.Age + f.Dt);
        }
        if (shell is { } s)
        {
            velocity += new Vector2(0, Gravity) * f.Dt;
            var next = s + velocity * f.Dt;
            if (next.Y >= Ground(next.X) || next.X < -50 || next.X > f.Engine.ScreenSize.X + 50)
            {
                shell = null;
                blast = (next, 0);
                return;
            }
            shell = next;
            if (trail.Count == 0 || Vector2.Distance(trail[^1], next) >= 9)
            {
                trail.Add(next);
            }
            return;
        }
        nextShot -= f.Dt;
        if (nextShot > 0)
        {
            return;
        }
        // fire at the other tank, give or take: work out the speed that lands a shell that far at this angle
        shooter = 1 - shooter;
        var angle = BarrelAngle(shooter);
        var from = Art.Muzzle(new(tanks[shooter].X, Ground(tanks[shooter].X)), angle, TankScale);
        var target = tanks[1 - shooter].X + (random.NextSingle() - 0.5f) * 160;
        var elevation = (shooter == 0 ? angle : 180 - angle) * MathF.PI / 180;
        var speed = MathF.Sqrt(Gravity * MathF.Abs(target - from.X) / MathF.Sin(2 * elevation));
        var radians = angle * MathF.PI / 180;
        velocity = new Vector2(MathF.Cos(radians), -MathF.Sin(radians)) * speed;
        shell = from;
        trail.Clear();
        nextShot = 2.5f;
    }
}

/// <summary>Between rounds each human player in turn buys weapons; CPU players shop on their own.</summary>
sealed class ShopScene(Match match, int seat) : Scene
{
    /// <summary>Lets the CPUs from this seat on do their shopping, then opens the shop for the next human, or starts the round.</summary>
    public static void Next(Engine engine, Match match, int seat)
    {
        while (seat < match.Players.Count && match.Players[seat].Cpu)
        {
            match.Update(CpuShop(match, match.Players[seat]));
            seat++;
        }
        if (seat < match.Players.Count)
        {
            BarrageGame.Go(engine, "shop", () => new ShopScene(match, seat));
            return;
        }
        BarrageGame.Go(engine, "play", () => new PlayScene(match));
    }

    static Commander CpuShop(Match match, Commander cpu)
    {
        var random = new Random();
        var player = cpu;
        // a CPU without a parachute buys one about half the time
        if (player.Parachutes == 0 && player.Money >= match.Tune.ParachutePrice && random.NextSingle() < 0.5f)
        {
            player = player with
            {
                Money = player.Money - match.Tune.ParachutePrice,
                Parachutes = 1,
            };
        }
        while (random.NextSingle() < 0.85f)
        {
            var affordable = match.Weapons.Where(w => !w.Unlimited && !w.Dirt && w.Price <= player.Money).ToList();
            if (affordable.Count == 0)
            {
                break;
            }
            player = Buy(player, affordable[random.Next(affordable.Count)]);
        }
        return player;
    }

    static Commander Buy(Commander player, Weapon weapon) => player with
    {
        Money = player.Money - weapon.Price,
        Ammo = player.Ammo.SetItem(weapon.Name, player.Ammo.GetValueOrDefault(weapon.Name) + weapon.Bundle),
    };

    Entity wallet;
    Entity parachute;
    readonly List<(Entity Button, Weapon Weapon)> buttons = [];

    Commander Me => match.Players[seat];

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#1a1f2e");
        var title = match.Round == 1 ? "ARMORY" : $"ARMORY  -  before round {match.Round} of {match.Rounds}";
        Menu.Centered(this, engine, title, 40, Color.Hex("#ff9a3c"), 44);
        Menu.Centered(this, engine, $"{Me.Name}, it's your turn to shop", 104, Me.Color, 30);
        wallet = World.Create(new Transform(new(0, 146)), new Label("", Color.Gold, 26));

        // the rows squeeze together when there are many weapons, so the list always fits above the hints
        var forSale = match.Weapons.Where(w => !w.Unlimited).ToList();
        var step = Math.Min(60f, 400f / (forSale.Count + 1));
        var y = 186f;
        foreach (var weapon in forSale)
        {
            var button = World.Create(new Transform(new(250, y)), new Button("", new(520, step - 8), e => Purchase(e, weapon)));
            buttons.Add((button, weapon));
            World.Create(new Transform(new(790, y + (step - 8) / 2 - 11)), new Label(Stats(weapon), Color.Hex(weapon.Color), 20));
            y += step;
        }
        parachute = World.Create(new Transform(new(250, y)), new Button("", new(520, step - 8), BuyParachute));
        World.Create(new Transform(new(790, y + (step - 8) / 2 - 11)), new Label("one use: stops one fall hurting you", Color.White, 20));
        y += step;
        var done = World.Create(new Transform(new(250, y + 8)), new Button("Done shopping", new(520, 46), e =>
        {
            Sounds.Play(e, Sfx.Click, 0.6f);
            Next(e, match, seat + 1);
        }));
        World.Res<UiState>().Focused = buttons.Count > 0 ? buttons[0].Button : done;

        Menu.Centered(this, engine, "Choose with {ui_up} {ui_down}, buy with {ui_confirm}", 662, Color.White, 20);
        Menu.BackTwiceToTitle(this, engine, 690);
        Refresh(engine);
    }

    /// <summary>What a weapon does, in a few words, for the shop.</summary>
    static string Stats(Weapon weapon)
    {
        if (weapon.Dirt)
        {
            return "piles up dirt";
        }
        var extra = weapon.Shots > 1 ? $"   x{weapon.Shots} shots"
            : weapon.Bounces > 0 ? $"   bounces {weapon.Bounces}x"
            : weapon.Split > 0 ? $"   splits in {weapon.Split}"
            : weapon.Bomblets > 0 ? $"   +{weapon.Bomblets} bomblets"
            : "";
        return $"blast {weapon.Radius:0}   damage {weapon.Damage:0}{extra}";
    }

    void BuyParachute(Engine engine)
    {
        if (Me.Money < match.Tune.ParachutePrice)
        {
            Sounds.Play(engine, Sfx.Denied, 0.6f);
            return;
        }
        Sounds.Play(engine, Sfx.Buy, 0.6f);
        match.Update(Me with
        {
            Money = Me.Money - match.Tune.ParachutePrice,
            Parachutes = Me.Parachutes + 1,
        });
        Refresh(engine);
    }

    void Purchase(Engine engine, Weapon weapon)
    {
        if (Me.Money < weapon.Price)
        {
            Sounds.Play(engine, Sfx.Denied, 0.6f);
            return;
        }
        Sounds.Play(engine, Sfx.Buy, 0.6f);
        match.Update(Buy(Me, weapon));
        Refresh(engine);
    }

    void Refresh(Engine engine)
    {
        var text = $"${Me.Money}";
        World.Set(wallet, new Label(text, Color.Gold, 26));
        World.Set(wallet, new Transform(new((engine.ScreenSize.X - engine.Renderer.MeasureText(text, 26).X) / 2, 146)));
        foreach (var (button, weapon) in buttons)
        {
            var afford = Me.Money >= weapon.Price ? "" : "  (too dear)";
            var label = $"{weapon.Name} x{weapon.Bundle}  -  ${weapon.Price}   [have {Me.Count(weapon)}]{afford}";
            World.Set(button, World.Get<Button>(button) with { Text = label });
        }
        var price = match.Tune.ParachutePrice;
        var dear = Me.Money >= price ? "" : "  (too dear)";
        World.Set(parachute, World.Get<Button>(parachute) with { Text = $"Parachute x1  -  ${price}   [have {Me.Parachutes}]{dear}" });
    }
}

/// <summary>The end of the match: who won the most rounds.</summary>
sealed class ResultsScene(Match match) : Scene
{
    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#1d2b4a");
        var standings = match.Players
            .OrderByDescending(p => p.Wins)
            .ThenByDescending(p => p.Kills)
            .ThenByDescending(p => p.Money)
            .ToList();
        var champion = standings[0];
        Menu.Centered(this, engine, "MATCH OVER", 60, Color.Hex("#ff9a3c"), 60);
        Menu.Centered(this, engine, $"{champion.Name} is the champion!", 140, champion.Color, 36);

        var x = engine.ScreenSize.X / 2 - 300;
        World.Create(new Transform(new(x, 210)), new Label("Player", Color.Gray, 20));
        World.Create(new Transform(new(x + 300, 210)), new Label("Wins", Color.Gray, 20));
        World.Create(new Transform(new(x + 400, 210)), new Label("Kills", Color.Gray, 20));
        World.Create(new Transform(new(x + 500, 210)), new Label("Money", Color.Gray, 20));
        for (var i = 0; i < standings.Count; i++)
        {
            var p = standings[i];
            var y = 244 + i * 34;
            World.Create(new Transform(new(x, y)), new Label($"{i + 1}. {p.Name}", p.Color, 24));
            World.Create(new Transform(new(x + 300, y)), new Label($"{p.Wins}", Color.White, 24));
            World.Create(new Transform(new(x + 400, y)), new Label($"{p.Kills}", Color.White, 24));
            World.Create(new Transform(new(x + 500, y)), new Label($"${p.Money}", Color.Gold, 24));
        }

        var again = Menu.CenteredButton(this, engine, "Play again", 540, e =>
        {
            ShopScene.Next(e, Match.Start(e, match.Options), 0);
        });
        Menu.CenteredButton(this, engine, "New game setup", 604, e => e.Scenes.Switch("setup"));
        World.Res<UiState>().Focused = again;

        Updates.Add((w, f) =>
        {
            if (f.Engine.Actions.PressedByAnyone("back"))
            {
                f.Engine.Scenes.Switch("title");
            }
        });
    }
}
