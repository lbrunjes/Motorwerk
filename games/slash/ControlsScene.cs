using Motorwerk;

namespace Slash;

/// <summary>Marks everything in one player's row, so rows can be rebuilt when controllers come and go.</summary>
record ControlsRow(int Player);

/// <summary>A button that rebinds one action for one player.</summary>
record BindButton(int Player, string Action);

/// <summary>
/// Key and button bindings. One row per connected input (keyboard + pad 1, then each extra pad) with a button per
/// action, and a row for the level editor's own controls. Pick a button, then press the key, pad button or stick
/// direction to use: keys replace the keyboard binding, pad presses replace the pad binding. Saved to the settings
/// file under "bindings", which the engine loads at start.
/// </summary>
sealed class ControlsScene : Scene
{
    const float Left = 196, Top = 150, RowHeight = 52, ButtonWidth = 128, Gap = 6, CaptureSeconds = 5;

    (int Player, string Action, double Started)? capturing;
    int[] shown = [];
    Entity hint;

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#101820");
        World.Res<UiState>().TextSize = 14;
        World.Create(new Transform(new(30, 26)), new Label("Controls", Color.Gold, 40));
        hint = World.Create(new Transform(new(30, 84)), new Label("", Color.Gray, 16));
        var done = World.Create(new Transform(new(1060, 26)), new Button("Done", new(190, 44), e => e.Scenes.Switch("title")));
        World.Create(new Transform(new(860, 26)), new Button("Reset all", new(190, 44), ResetAll));
        World.Res<UiState>().Focused = done;
        Updates.Add(Tick);
    }

    void Tick(World w, Frame f)
    {
        var engine = f.Engine;
        var connected = Enumerable.Range(0, InputState.MaxPads).Where(i => i == 0 || f.Input.Pads[i].Connected).ToArray();
        if (!connected.SequenceEqual(shown))
        {
            BuildRows(engine, connected);
        }

        if (capturing is not { } c)
        {
            w.Set(hint, w.Get<Label>(hint) with { Value = "Pick a control, then press the key or button you want for it. Back returns to the title." });
            if (engine.Actions.PressedByAnyone("back"))
            {
                engine.Scenes.Switch("title");
            }
            return;
        }

        var left = CaptureSeconds - (f.Time - c.Started);
        var label = SlashGame.Controls.Concat(SlashGame.EditorControls).First(x => x.Action == c.Action).Label;
        w.Set(hint, w.Get<Label>(hint) with { Value = $"P{c.Player + 1}: press a key or button for {label} ({Math.Ceiling(left)})   Escape cancels" });
        if (f.Time == c.Started)
        {
            return; // the press that opened the capture doesn't count
        }
        var cancel = f.Input.Pressed(Key.Escape) || left <= 0;
        var pressed = cancel ? null : engine.Actions.Capture(c.Player);
        if (!cancel && pressed is null)
        {
            return;
        }

        if (pressed is not null)
        {
            var keep = engine.Actions.BindingsFor(c.Action, c.Player).Where(b => b.IsKeyboard != pressed.IsKeyboard);
            engine.Actions.Rebind(c.Player, c.Action, [pressed, .. keep]);
            Save(engine);
        }
        capturing = null;
        w.Res<UiState>().Paused = false;
        RefreshButtons(engine);
    }

    static void Save(Engine engine)
    {
        engine.Settings.Set("bindings", engine.Actions.Export());
        engine.Settings.Save();
    }

    void ResetAll(Engine engine)
    {
        for (var p = 0; p < InputState.MaxPads; p++)
        {
            engine.Actions.ResetPlayer(p);
        }
        Save(engine);
        RefreshButtons(engine);
    }

    /// <summary>Column headings, then a row of bind buttons for each player, then the editor's row for player 1.</summary>
    void BuildRows(Engine engine, int[] players)
    {
        foreach (var (e, _) in World.Query<ControlsRow>().ToList())
        {
            World.Destroy(e);
        }
        shown = players;
        Headings(SlashGame.Controls, Top - 24);
        for (var row = 0; row < players.Length; row++)
        {
            var p = players[row];
            Row(p == 0 ? "Keyboard / Pad 1" : $"Pad {p + 1}", p, SlashGame.Controls, Top + row * RowHeight, SlashGame.PlayerColors[p]);
        }
        var editorTop = Top + players.Length * RowHeight + 40;
        World.Create(new Transform(new(30, editorTop - 30)), new Label("Level editor", Color.Gold, 18), new ControlsRow(-1));
        Headings(SlashGame.EditorControls, editorTop - 24);
        Row("Keyboard / Pad 1", 0, SlashGame.EditorControls, editorTop, Color.Gray);
        RefreshButtons(engine);
    }

    void Headings((string Action, string Label)[] controls, float y)
    {
        for (var i = 0; i < controls.Length; i++)
        {
            World.Create(new Transform(new(Left + i * (ButtonWidth + Gap), y)), new Label(controls[i].Label, Color.White, 15), new ControlsRow(-1));
        }
    }

    void Row(string device, int player, (string Action, string Label)[] controls, float y, Color color)
    {
        World.Create(new Transform(new(30, y + 12)), new Label(device, color, 16), new ControlsRow(player));
        for (var i = 0; i < controls.Length; i++)
        {
            var action = controls[i].Action;
            World.Create(
                new Transform(new(Left + i * (ButtonWidth + Gap), y)),
                new Button("", new(ButtonWidth, 44), e => StartCapture(e, player, action)),
                new BindButton(player, action),
                new ControlsRow(player));
        }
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
}
