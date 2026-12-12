using System.Collections.Frozen;
using Motorwerk;

namespace Platformer;

/// <summary>
/// One device's controls this frame: a pad, or one of the two keyboard layouts (two players can share a keyboard).
/// X is -1..1 (sticks give in-between values). Held counts the device's buttons or keys that are down (the
/// secret grow move needs four). Pressed holds the buttons that went down this frame.
/// </summary>
public sealed record Controls(string Id, string Name, float X, int Held, FrozenSet<string> Down, FrozenSet<string> Pressed)
{
    /// <summary>Everything a device can do. up / down / confirm / cancel / menu also drive the level menu.</summary>
    public static readonly string[] Buttons =
        ["jump", "use", "throw", "rename", "start", "leave", "color_next", "color_prev", "up", "down", "menu", "confirm", "cancel"];

    public bool this[string button] => Down.Contains(button);

    public bool Hit(string button) => Pressed.Contains(button);

    public bool IsKeyboard => Id.StartsWith("kb");

    /// <summary>The same controls with nothing newly pressed (for extra physics steps in one frame).</summary>
    public Controls Steady() => this with { Pressed = FrozenSet<string>.Empty };

    /// <summary>The two keyboard layouts: action prefix, id and name.</summary>
    static readonly (string Prefix, string Id, string Name)[] Keyboards =
        [("k1_", "kb1", "Keyboard (WASD)"), ("k2_", "kb2", "Keyboard (Arrows)")];

    /// <summary>
    /// Binds every action. Pad actions ("jump", ...) carry only pad buttons, so each pad is its own player; the
    /// keyboard layouts have their own actions ("k1_jump", "k2_jump", ...), read as player 0.
    /// </summary>
    public static void Bind(Engine engine)
    {
        var a = engine.Actions;
        a.Bind("left", "Pad.DPadLeft", "Pad.LeftX-");
        a.Bind("right", "Pad.DPadRight", "Pad.LeftX+");
        a.Bind("up", "Pad.DPadUp", "Pad.LeftY-");
        a.Bind("down", "Pad.DPadDown", "Pad.LeftY+");
        a.Bind("jump", "Pad.South");
        a.Bind("use", "Pad.East");
        a.Bind("throw", "Pad.West");
        a.Bind("rename", "Pad.North");
        a.Bind("color_next", "Pad.RightShoulder");
        a.Bind("color_prev", "Pad.LeftShoulder");
        a.Bind("start", "Pad.Start");
        a.Bind("leave", "Pad.Back");

        a.Bind("k1_left", "A");
        a.Bind("k1_right", "D");
        a.Bind("k1_down", "S");
        a.Bind("k1_up", "W");
        a.Bind("k1_jump", "W", "Space");
        a.Bind("k1_use", "E");
        a.Bind("k1_throw", "F");
        a.Bind("k1_rename", "R");
        a.Bind("k1_color_next", "Q");
        a.Bind("k1_leave", "Escape");
        a.Bind("k1_menu", "Tab");

        a.Bind("k2_left", "Left");
        a.Bind("k2_right", "Right");
        a.Bind("k2_down", "Down");
        a.Bind("k2_up", "Up");
        a.Bind("k2_jump", "Up");
        a.Bind("k2_use", "Return");
        a.Bind("k2_throw", "RightShift");
        a.Bind("k2_rename", "Period");
        a.Bind("k2_color_next", "Slash");
        a.Bind("k2_leave", "Backspace");

        a.Bind("mute", "M");
        a.Bind("pad_info", "F2");
    }

    /// <summary>Reads every connected pad and both keyboard layouts. Pressed compares with last frame's controls.</summary>
    public static Dictionary<string, Controls> Poll(Engine engine, IReadOnlyDictionary<string, Controls> previous)
    {
        var a = engine.Actions;
        var input = engine.Input;
        var devices = new Dictionary<string, Controls>();
        for (var i = 0; i < InputState.MaxPads; i++)
        {
            var pad = input.Pads[i];
            if (!pad.Connected)
            {
                continue;
            }
            bool Held(string action) => a.Held(action, i);
            var down = new HashSet<string>(Controls.Buttons.Where(b => b is not ("menu" or "confirm" or "cancel") && Held(b)));
            Also(down, "menu", Held("start"));
            Also(down, "confirm", Held("jump"));
            Also(down, "cancel", Held("use") || Held("leave"));
            var held = Enum.GetValues<PadButton>().Count(pad.Held)
                + (pad.Axis(PadAxis.LeftTrigger) > 0.5f ? 1 : 0)
                + (pad.Axis(PadAxis.RightTrigger) > 0.5f ? 1 : 0);
            var x = a.Value("right", i) - a.Value("left", i);
            devices[$"pad{i}"] = Make($"pad{i}", pad.Name == "" ? $"Gamepad {i + 1}" : pad.Name, x, held, down, previous);
        }
        foreach (var (prefix, id, name) in Keyboards)
        {
            bool Held(string action) => a.Names.Contains(prefix + action) && a.Held(prefix + action, 0);
            var down = new HashSet<string>(Controls.Buttons.Where(b => b is not ("start" or "confirm" or "cancel") && Held(b)));
            Also(down, "start", Held("jump"));
            Also(down, "confirm", Held("jump") || Held("use"));
            Also(down, "cancel", Held("leave"));
            var keys = a.Names.Where(n => n.StartsWith(prefix))
                .SelectMany(n => a.BindingsFor(n, 0)).OfType<KeyBinding>().Select(k => k.Key).Distinct();
            var x = (Held("right") ? 1 : 0) - (Held("left") ? 1 : 0);
            devices[id] = Make(id, name, x, keys.Count(input.Held), down, previous);
        }
        return devices;
    }

    static void Also(HashSet<string> down, string button, bool held)
    {
        if (held)
        {
            down.Add(button);
        }
    }

    static Controls Make(string id, string name, float x, int held, HashSet<string> down, IReadOnlyDictionary<string, Controls> previous)
    {
        var before = previous.TryGetValue(id, out var p) ? p.Down : FrozenSet<string>.Empty;
        return new(id, name, x, held, down.ToFrozenSet(), down.Where(b => !before.Contains(b)).ToFrozenSet());
    }
}
