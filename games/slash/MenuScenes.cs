using System.Numerics;
using Motorwerk;

namespace Slash;

/// <summary>Text centred across the screen, used by every menu.</summary>
static class Menu
{
    public static Entity Centered(Scene scene, Engine engine, string text, float y, Color color, float size) =>
        scene.World.Create(new Transform(new((engine.ScreenSize.X - Icons.MeasureText(engine, text, size).X) / 2, y)), new Label(text, color, size));

    public static Entity CenteredButton(Scene scene, Engine engine, string text, float y, Action<Engine> click) =>
        scene.World.Create(new Transform(new(engine.ScreenSize.X / 2 - 170, y)), new Button(text, new(340, 52), e =>
        {
            Sounds.Play(e, Sfx.Click, 0.5f);
            click(e);
        }));
}

sealed class TitleScene : Scene
{
    /// <summary>A player bouncing on the title screen: feet position, upward speed, and time left before the next jump.</summary>
    record struct Jumper(float X, float Y, float Vy, float Wait, bool FlipX);

    Jumper[] jumpers = [];
    float time;

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#101820");
        var screen = engine.ScreenSize;
        var floor = screen.Y - Level.Cell;
        var scenery = new Scenery(SlashGame.Title, "Auto");
        var heroes = Art.LoadHeroes(engine);
        var random = new Random();
        // four players either side of the menu, facing in towards it
        jumpers = [.. Enumerable.Range(0, heroes.Length).Select(i => new Jumper(
            i < 4 ? 50 + i * 56 : screen.X - 50 - (i - 4) * 56, floor, 0, random.NextSingle(), i >= 4))];

        Updates.Add((w, f) =>
        {
            time += f.Dt;
            for (var i = 0; i < jumpers.Length; i++)
            {
                var j = jumpers[i];
                if (j.Y >= floor && j.Wait > 0)
                {
                    jumpers[i] = j with { Wait = j.Wait - f.Dt };
                    continue;
                }
                var vy = j.Y >= floor ? -(480 + random.NextSingle() * 260) : j.Vy + 1700 * f.Dt;
                var y = j.Y + vy * f.Dt;
                jumpers[i] = y < floor
                    ? j with { Y = y, Vy = vy }
                    : j with { Y = floor, Vy = 0, Wait = 0.1f + random.NextSingle() * 0.5f };
            }
        });

        // behind the menu: scrolling scenery, a steel floor, a dark panel for the text, and the jumping players
        Draws.Insert(0, (w, r) =>
        {
            scenery.Draw(r, time * 25, screen);
            for (var x = 0f; x < screen.X; x += Level.Cell)
            {
                Art.Tile(r, Tiles.Floor, new(x, floor), time);
            }
            r.FillRect(new RectF(screen.X / 2 - 350, 90, 700, 580), Color.Black with { A = 130 });
            for (var i = 0; i < jumpers.Length; i++)
            {
                var j = jumpers[i];
                var name = j.Y < floor ? j.Vy < 0 ? "jump" : "fall" : "idle";
                var frames = heroes[i].Animations.TryGetValue(name, out var anim) ? anim.Frames : [0];
                var frame = frames[(int)(time / (anim?.FrameTime ?? 0.15f) + i) % frames.Length];
                Art.Sprite(r, heroes[i], frame, new RectF(j.X - 13, j.Y - 56, 26, 56), j.FlipX);
            }
        });

        Menu.Centered(this, engine, SlashGame.Title, 110, Color.Hex("#ff5c5c"), 80);
        Menu.Centered(this, engine, "run  -  jump  -  duck  -  slash  -  shoot", 210, Color.Gray, 22);

        var play = Menu.CenteredButton(this, engine, "Play", 290, e => SlashGame.Play(e, 0));
        Menu.CenteredButton(this, engine, "Level Editor", 352, e => e.Scenes.Switch("editmenu"));
        Menu.CenteredButton(this, engine, "Controls", 414, e => e.Scenes.Switch("controls"));
        Menu.CenteredButton(this, engine, "Quit", 476, e => e.Quit());
        World.Res<UiState>().Focused = play;

        Menu.Centered(this, engine, "Move: WASD / arrows    Jump: Space    Shoot: J    Slash: K    Duck: S / Down", 568, Color.White, 18);
        Menu.Centered(this, engine, "Pad: {Pad.LStick} or {Pad.DPad} move, {jump} jump, {shoot} shoot, {melee} slash.   Up at a door to go through it.", 598, Color.White, 18);
        const string plugText = "Plug in more controllers to play together (up to 8).";
        const string quitText = "Press {back} again to quit //SLASH//";
        var plug = Menu.Centered(this, engine, plugText, 640, Color.Gray, 18);
        var ask = Menu.Centered(this, engine, quitText, 640, Color.Gold, 18);
        World.Set(ask, World.Get<Label>(ask) with { Value = "" });

        // B sits right next to A on a pad, so the first press of back only asks; a second within 3 seconds quits.
        var asking = 0f;
        Updates.Add((w, f) =>
        {
            var wasAsking = asking > 0;
            asking = MathF.Max(0, asking - f.Dt);
            if (f.Engine.Actions.PressedByAnyone("back"))
            {
                if (asking > 0)
                {
                    f.Engine.Quit();
                    return;
                }
                asking = 3;
            }
            if (asking > 0 != wasAsking)
            {
                w.Set(plug, w.Get<Label>(plug) with { Value = asking > 0 ? "" : plugText });
                w.Set(ask, w.Get<Label>(ask) with { Value = asking > 0 ? quitText : "" });
            }
        });
    }
}

/// <summary>Pick a level to edit or play, add a new one or delete one. Names and authors are edited in the editor.</summary>
sealed class EditorMenuScene : Scene
{
    /// <summary>Remembered between visits, so coming back from the editor keeps the same level picked.</summary>
    public static int Selected;

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#101820");
        var levels = LevelStore.Load(engine);
        Selected = Math.Clamp(Selected, 0, levels.Count - 1);
        var center = engine.ScreenSize.X / 2;
        Menu.Centered(this, engine, "Level Editor", 60, Color.Gold, 48);

        static string About(LevelData l) =>
            $"{(l.Author is { Length: > 0 } a ? $"by {a}" : "no author yet")}   -   {l.Rows.FirstOrDefault()?.Length ?? 0} tiles wide   -   {l.Theme} scenery";
        World.Create(new Transform(new(center - 330, 172)), new Label("Level", Color.Gray, 20));
        var about = World.Create(new Transform(new(center - 200, 222)), new Label(About(levels[Selected]), Color.Gray, 16));
        World.Create(new Transform(new(center - 200, 160)), new Dropdown([.. levels.Select((l, i) => $"{i + 1}. {l.Name}")], new(400, 48), Selected,
            (e, i) =>
            {
                Selected = i;
                World.Set(about, World.Get<Label>(about) with { Value = About(levels[i]) });
            }));

        var edit = Menu.CenteredButton(this, engine, "Edit level", 290, e =>
        {
            var at = Selected;
            SlashGame.Go(e, "editor", () => new EditorScene(at));
        });
        Menu.CenteredButton(this, engine, "Play from this level", 352, e => SlashGame.Play(e, Selected));
        Menu.CenteredButton(this, engine, "New level", 414, e =>
        {
            levels.Add(Level.Blank($"Level {levels.Count + 1}"));
            LevelStore.Save(e, levels);
            Selected = levels.Count - 1;
            var at = Selected;
            SlashGame.Go(e, "editor", () => new EditorScene(at));
        });
        Menu.CenteredButton(this, engine, "Delete level", 476, e =>
        {
            if (levels.Count <= 1)
            {
                return; // always keep one
            }
            levels.RemoveAt(Selected);
            LevelStore.Save(e, levels);
            Selected = Math.Max(0, Selected - 1);
            e.Scenes.Switch("editmenu");
        });
        Menu.CenteredButton(this, engine, "Back", 538, e => e.Scenes.Switch("title"));
        World.Res<UiState>().Focused = edit;

        Menu.Centered(this, engine, $"Levels are saved in the settings file ({levels.Count} now).", 660, Color.Gray, 16);
        Updates.Add((w, f) =>
        {
            if (!w.Res<UiState>().ListOpen && f.Engine.Actions.PressedByAnyone("back"))
            {
                f.Engine.Scenes.Switch("title");
            }
        });
    }
}

/// <summary>After the last level: who slashed and shot the most monsters.</summary>
sealed class EndScene(List<(int Player, int Kills)> scores) : Scene
{
    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#101820");
        Menu.Centered(this, engine, "YOU WIN!", 120, Art.ExitColor, 72);
        Menu.Centered(this, engine, "Monsters beaten", 230, Color.Gray, 24);
        var y = 280f;
        foreach (var (player, kills) in scores.OrderByDescending(s => s.Kills))
        {
            Menu.Centered(this, engine, $"P{player + 1}:  {kills}", y, SlashGame.PlayerColors[player], 30);
            y += 44;
        }
        var done = Menu.CenteredButton(this, engine, "Back to title", Math.Max(y + 30, 480), e => e.Scenes.Switch("title"));
        World.Res<UiState>().Focused = done;
        Updates.Add((w, f) =>
        {
            if (f.Engine.Actions.PressedByAnyone("back"))
            {
                f.Engine.Scenes.Switch("title");
            }
        });
    }
}
