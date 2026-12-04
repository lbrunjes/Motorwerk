using System.Numerics;

namespace Motorwerk;

public abstract record Binding
{
    /// <summary>True for keyboard and mouse bindings (which only ever belong to player 0).</summary>
    public bool IsKeyboard => this is KeyBinding or MouseBinding;

    /// <summary>Short text for menus, e.g. "W", "Pad A", "D-pad Up", "L-stick Left".</summary>
    public abstract string Label { get; }

    /// <summary>Parses "Space", "Key.Space", "Pad.South", "Pad.LeftX+", "Pad.LeftY-" or "Mouse.Left".</summary>
    public static Binding Parse(string text)
    {
        var parts = text.Split('.', 2);
        var (kind, name) = parts.Length == 2 ? (parts[0], parts[1]) : ("Key", parts[0]);
        return kind switch
        {
            "Key" => new KeyBinding(Enum.Parse<Key>(name, true)),
            "Mouse" => new MouseBinding(Enum.Parse<MouseButton>(name, true)),
            "Pad" when name.EndsWith('+') || name.EndsWith('-') =>
                new AxisBinding(Enum.Parse<PadAxis>(name[..^1], true), name[^1] == '+' ? 1 : -1),
            "Pad" => new PadBinding(Enum.Parse<PadButton>(name, true)),
            _ => throw new FormatException($"Unknown binding '{text}'. Try Key.Space, Pad.South, Pad.LeftX+ or Mouse.Left."),
        };
    }
}

// ToString gives the text Parse reads back, so bindings round-trip through game.settings.json.
public sealed record KeyBinding(Key Key) : Binding
{
    public override string Label => Key.ToString();
    public override string ToString() => $"Key.{Key}";
}

public sealed record MouseBinding(MouseButton Button) : Binding
{
    public override string Label => $"Mouse {Button}";
    public override string ToString() => $"Mouse.{Button}";
}

public sealed record PadBinding(PadButton Button) : Binding
{
    public override string Label => Button switch
    {
        PadButton.South => "Pad A",
        PadButton.East => "Pad B",
        PadButton.West => "Pad X",
        PadButton.North => "Pad Y",
        PadButton.LeftShoulder => "LB",
        PadButton.RightShoulder => "RB",
        PadButton.DPadUp or PadButton.DPadDown or PadButton.DPadLeft or PadButton.DPadRight => $"D-pad {Button.ToString()[4..]}",
        _ => $"Pad {Button}",
    };
    public override string ToString() => $"Pad.{Button}";
}

public sealed record AxisBinding(PadAxis Axis, int Sign, float Threshold = 0.5f) : Binding
{
    public override string Label => (Axis, Sign > 0) switch
    {
        (PadAxis.LeftTrigger, _) => "LT",
        (PadAxis.RightTrigger, _) => "RT",
        (PadAxis.LeftX or PadAxis.RightX, var plus) => $"{Axis.ToString()[0]}-stick {(plus ? "Right" : "Left")}",
        (_, var plus) => $"{Axis.ToString()[0]}-stick {(plus ? "Down" : "Up")}",
    };
    public override string ToString() => $"Pad.{Axis}{(Sign > 0 ? "+" : "-")}";
}

/// <summary>
/// Named actions ("jump", "left", "ui_confirm") bound to keys, mouse buttons, pad buttons and sticks.
/// <see cref="Bind"/> sets the defaults every player starts with; <see cref="Rebind"/> changes one
/// player's bindings (e.g. from a controls menu). Keyboard and mouse bindings count for player 0;
/// pad bindings use that player's pad. Per-player bindings are saved in game.settings.json under
/// "bindings": { "0": { "jump": ["Key.Space", "Pad.South"] } }.
/// </summary>
public sealed class ActionMap(InputState input)
{
    readonly Dictionary<string, List<Binding>> defaults = [];
    readonly Dictionary<(int Player, string Action), List<Binding>> overrides = [];

    /// <summary>Every action that has default bindings, in the order they were bound.</summary>
    public IEnumerable<string> Names => defaults.Keys;

    /// <summary>Adds default bindings for an action (for every player).</summary>
    public void Bind(string action, params string[] bindings)
    {
        if (!defaults.TryGetValue(action, out var list)) defaults[action] = list = [];
        list.AddRange(bindings.Select(Binding.Parse));
    }

    /// <summary>Replaces one player's bindings for an action.</summary>
    public void Rebind(int player, string action, IEnumerable<Binding> bindings) => overrides[(player, action)] = [.. bindings];

    /// <summary>Forgets a player's changes so they use the defaults again.</summary>
    public void ResetPlayer(int player)
    {
        foreach (var key in overrides.Keys.Where(k => k.Player == player).ToList()) overrides.Remove(key);
    }

    public IReadOnlyList<Binding> BindingsFor(string action, int player) =>
        overrides.TryGetValue((player, action), out var own) ? own
        : defaults.TryGetValue(action, out var shared) ? shared
        : [];

    public bool Held(string action, int player = 0) => Check(action, player, previous: false);
    public bool Pressed(string action, int player = 0) => Held(action, player) && !Check(action, player, previous: true);
    public bool Released(string action, int player = 0) => !Held(action, player) && Check(action, player, previous: true);

    /// <summary>True if any player pressed the action this frame (menus, "back", pause...).</summary>
    public bool PressedByAnyone(string action) => Enumerable.Range(0, InputState.MaxPads).Any(p => Pressed(action, p));

    /// <summary>How far the action is pushed, 0 to 1: sticks give in-between values, keys and buttons 0 or 1.</summary>
    public float Value(string action, int player = 0)
    {
        var pad = input.Pads[player];
        return BindingsFor(action, player).Select(b => b switch
        {
            AxisBinding a => Math.Max(0, pad.Axes[(int)a.Axis] * a.Sign),
            _ => State(b, player, previous: false) ? 1f : 0f,
        }).DefaultIfEmpty(0).Max();
    }

    /// <summary>A direction from four actions (e.g. "left", "right", "up", "down"); length at most 1.</summary>
    public Vector2 Direction(int player, string left, string right, string up, string down)
    {
        var dir = new Vector2(Value(right, player) - Value(left, player), Value(down, player) - Value(up, player));
        return dir.LengthSquared() > 1 ? Vector2.Normalize(dir) : dir;
    }

    /// <summary>
    /// The first key, pad button or stick direction this player started pressing this frame, or null.
    /// Use it in a controls menu to learn what the player wants to bind.
    /// </summary>
    public Binding? Capture(int player)
    {
        var pad = input.Pads[player];
        if (player == 0 && Enum.GetValues<Key>().Where(input.Pressed).Select(k => new KeyBinding(k)).FirstOrDefault() is { } key)
            return key;
        if (Enum.GetValues<PadButton>().Where(pad.Pressed).Select(b => new PadBinding(b)).FirstOrDefault() is { } button)
            return button;
        foreach (var axis in Enum.GetValues<PadAxis>())
        {
            foreach (var sign in new[] { 1, -1 })
            {
                if (pad.Axes[(int)axis] * sign > 0.5f && pad.PrevAxes[(int)axis] * sign <= 0.5f)
                    return new AxisBinding(axis, sign);
            }
        }

        return null;
    }

    /// <summary>Per-player changes, in the shape saved under "bindings" in game.settings.json.</summary>
    public Dictionary<int, Dictionary<string, string[]>> Export() =>
        overrides.GroupBy(o => o.Key.Player).ToDictionary(
            g => g.Key,
            g => g.ToDictionary(o => o.Key.Action, o => o.Value.Select(b => b.ToString()).ToArray()));

    /// <summary>Restores per-player changes saved by <see cref="Export"/>. Unreadable bindings are skipped.</summary>
    public void Load(IDictionary<int, Dictionary<string, string[]>> players)
    {
        foreach (var (player, actions) in players.Where(p => p.Key is >= 0 and < InputState.MaxPads))
        {
            foreach (var (action, bindings) in actions)
            {
                var parsed = new List<Binding>();
                foreach (var text in bindings)
                {
                    try { parsed.Add(Binding.Parse(text)); }
                    catch (Exception e) when (e is FormatException or ArgumentException)
                    {
                        Console.Error.WriteLine($"Skipping binding '{text}' for {action}: {e.Message}");
                    }
                }
                Rebind(player, action, parsed);
            }
        }
    }

    bool Check(string action, int player, bool previous) => BindingsFor(action, player).Any(b => State(b, player, previous));

    bool State(Binding binding, int player, bool previous)
    {
        var pad = input.Pads[player];
        return binding switch
        {
            KeyBinding k => player == 0 && (previous ? input.PrevKeys : input.Keys)[(int)k.Key],
            MouseBinding m => player == 0 && (previous ? input.PrevMouse : input.Mouse)[(int)m.Button],
            PadBinding p => (previous ? pad.Prev : pad.Now)[(int)p.Button],
            AxisBinding a => (previous ? pad.PrevAxes : pad.Axes)[(int)a.Axis] * a.Sign > a.Threshold,
            _ => false,
        };
    }
}
