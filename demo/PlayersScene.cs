using System.Numerics;
using Motorwerk;

namespace Demo;

/// <summary>Marks everything in one player's row, so rows can be rebuilt when controllers come and go.</summary>
record PlayerRow(int Player);

/// <summary>A button that rebinds one action for one player.</summary>
record BindButton(int Player, string Action);

/// <summary>
/// One row per connected input (keyboard + pad 1, then each extra pad): the player's name and a
/// button per action. Click a button, then press the key, button or stick direction to use.
/// Keys replace the keyboard bindings, pad presses replace the pad bindings.
/// </summary>
sealed class PlayersScene : Scene
{
    const float Top = 130, RowHeight = 64, ButtonWidth = 150, CaptureSeconds = 5;

    (int Player, string Action, double Started)? capturing;
    int[] shown = [];
    Entity hint;

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#14213d");
        World.Res<UiState>().TextSize = 16;
        World.Create(new Transform(new(40, 30)), new Label("Players & Controls", Color.Gold, 40));
        hint = World.Create(new Transform(new(40, 84)), new Label("", Color.Gray, 16));
        for (var i = 0; i < DemoGame.Controls.Length; i++)
            World.Create(new Transform(new(440 + i * (ButtonWidth + 8), Top - 24)), new Label(DemoGame.Controls[i].Label, Color.White, 16));
        World.Create(new Transform(new(40, 660)), new Button("Done", new(200, 44), e => e.Scenes.Switch("title")));
        Updates.Add(Tick);
    }

    public override void Exit(Engine engine) => SaveNames(engine);

    void Tick(World w, Frame f)
    {
        var engine = f.Engine;
        var connected = Enumerable.Range(0, InputState.MaxPads).Where(i => i == 0 || f.Input.Pads[i].Connected).ToArray();
        if (!connected.SequenceEqual(shown)) BuildRows(engine, connected);

        if (capturing is not { } c)
        {
            w.Set(hint, w.Get<Label>(hint) with { Value = "Pick a box to type a name, or a control to change it. Back returns to the title." });
            if (engine.Actions.PressedByAnyone("back")) engine.Scenes.Switch("title");
            return;
        }

        var left = CaptureSeconds - (f.Time - c.Started);
        w.Set(hint, w.Get<Label>(hint) with { Value = $"{DemoGame.PlayerName(engine, c.Player)}: press a key or button for {c.Action} ({Math.Ceiling(left)})  Escape cancels" });
        if (f.Time == c.Started) return; // the press that opened the capture doesn't count
        var cancel = f.Input.Pressed(Key.Escape) || left <= 0;
        var pressed = cancel ? null : engine.Actions.Capture(c.Player);
        if (!cancel && pressed is null) return;

        if (pressed is not null)
        {
            var keep = engine.Actions.BindingsFor(c.Action, c.Player).Where(b => b.IsKeyboard != pressed.IsKeyboard);
            engine.Actions.Rebind(c.Player, c.Action, [pressed, .. keep]);
            engine.Settings.Set("bindings", engine.Actions.Export());
            engine.Settings.Save();
        }
        capturing = null;
        w.Res<UiState>().Paused = false;
        RefreshButtons(engine);
    }

    void BuildRows(Engine engine, int[] players)
    {
        SaveNames(engine);
        foreach (var (e, _) in World.Query<PlayerRow>().ToList()) World.Destroy(e);
        shown = players;
        for (var row = 0; row < players.Length; row++)
        {
            var p = players[row];
            var y = Top + row * RowHeight;
            var device = p == 0 ? "Keyboard / Pad 1" : $"Pad {p + 1}";
            World.Create(new Transform(new(40, y + 14)), new Label(device, Color.Gray, 16), new PlayerRow(p));
            World.Create(new Transform(new(190, y)), new TextInput(engine.Settings.Get<string[]>("players", []).ElementAtOrDefault(p) ?? "", new(230, 48), $"P{p + 1}", 12), new PlayerRow(p));
            for (var i = 0; i < DemoGame.Controls.Length; i++)
            {
                var action = DemoGame.Controls[i].Action;
                World.Create(
                    new Transform(new(440 + i * (ButtonWidth + 8), y)),
                    new Button("", new(ButtonWidth, 48), e => StartCapture(e, p, action)),
                    new BindButton(p, action),
                    new PlayerRow(p));
            }
        }
        RefreshButtons(engine);
    }

    void StartCapture(Engine engine, int player, string action)
    {
        capturing = (player, action, engine.Time);
        World.Res<UiState>().Paused = true;
        RefreshButtons(engine);
    }

    /// <summary>Button text: the first keyboard binding (player 1 only) and the first pad binding.</summary>
    void RefreshButtons(Engine engine)
    {
        foreach (var (e, bind, button) in World.Query<BindButton, Button>().ToList())
        {
            var bindings = engine.Actions.BindingsFor(bind.Action, bind.Player);
            var text = capturing is { } c && c.Player == bind.Player && c.Action == bind.Action
                ? "Press..."
                : string.Join(" / ", new[]
                {
                    bind.Player == 0 ? bindings.FirstOrDefault(b => b.IsKeyboard) : null,
                    bindings.FirstOrDefault(b => !b.IsKeyboard),
                }.OfType<Binding>().Select(b => Icons.FrameOf(b) is null ? b.Label : $"{{{b}}}").DefaultIfEmpty("(none)"));
            World.Set(e, button with { Text = text });
        }
    }

    void SaveNames(Engine engine)
    {
        var names = engine.Settings.Get<string[]>("players", []);
        Array.Resize(ref names, InputState.MaxPads);
        foreach (var (_, row, box) in World.Query<PlayerRow, TextInput>()) names[row.Player] = box.Value.Trim();
        engine.Settings.Set("players", names.Select(n => n ?? "").ToArray());
        engine.Settings.Save();
    }
}
