using System.Numerics;

namespace Motorwerk;

public sealed class Gamepad
{
    internal readonly bool[] Now = new bool[15], Prev = new bool[15];
    internal readonly float[] Axes = new float[6], PrevAxes = new float[6];

    public bool Connected { get; internal set; }
    public string Name { get; internal set; } = "";

    public bool Held(PadButton b) => Now[(int)b];
    public bool Pressed(PadButton b) => Now[(int)b] && !Prev[(int)b];
    public bool Released(PadButton b) => !Now[(int)b] && Prev[(int)b];
    public float Axis(PadAxis a) => Axes[(int)a];
    public Vector2 LeftStick => new(Axes[0], Axes[1]);
    public Vector2 RightStick => new(Axes[2], Axes[3]);
}

/// <summary>
/// Keyboard, mouse, text and up to 8 gamepads. Updated once per frame by the platform;
/// "Pressed" and "Released" are true only on the frame the change happened.
/// </summary>
public sealed class InputState
{
    public const int MaxPads = 8;

    internal readonly bool[] Keys = new bool[512], PrevKeys = new bool[512];
    internal readonly bool[] Mouse = new bool[8], PrevMouse = new bool[8];
    internal readonly List<Key> KeyEventList = [];

    public Gamepad[] Pads { get; } = [.. Enumerable.Range(0, MaxPads).Select(_ => new Gamepad())];
    public Vector2 MousePosition { get; internal set; }
    /// <summary>Where the mouse was last frame (MousePosition != PreviousMousePosition means it moved).</summary>
    public Vector2 PreviousMousePosition { get; private set; }

    /// <summary>How far the mouse wheel turned this frame, in notches: positive is scrolling up (away from you).</summary>
    public float MouseWheel { get; internal set; }

    /// <summary>Text typed this frame (already respects shift, keyboard layout, IME).</summary>
    public string TypedText { get; internal set; } = "";

    /// <summary>Key-down events this frame including auto-repeat; handy for holding backspace.</summary>
    public IReadOnlyList<Key> KeyEvents => KeyEventList;

    public bool Held(Key k) => Keys[(int)k];
    public bool Pressed(Key k) => Keys[(int)k] && !PrevKeys[(int)k];
    public bool Released(Key k) => !Keys[(int)k] && PrevKeys[(int)k];
    public bool MouseHeld(MouseButton b) => Mouse[(int)b];
    public bool MousePressed(MouseButton b) => Mouse[(int)b] && !PrevMouse[(int)b];
    public bool MouseReleased(MouseButton b) => !Mouse[(int)b] && PrevMouse[(int)b];

    /// <summary>
    /// A movement direction for a player: their pad's left stick or d-pad, plus WASD/arrows for player 0.
    /// Length is at most 1.
    /// </summary>
    public Vector2 Move(int player)
    {
        var pad = Pads[player];
        var dir = pad.LeftStick + new Vector2(
            (pad.Held(PadButton.DPadRight) ? 1 : 0) - (pad.Held(PadButton.DPadLeft) ? 1 : 0),
            (pad.Held(PadButton.DPadDown) ? 1 : 0) - (pad.Held(PadButton.DPadUp) ? 1 : 0));
        if (player == 0)
        {
            dir += new Vector2(
                (Held(Key.D) || Held(Key.Right) ? 1 : 0) - (Held(Key.A) || Held(Key.Left) ? 1 : 0),
                (Held(Key.S) || Held(Key.Down) ? 1 : 0) - (Held(Key.W) || Held(Key.Up) ? 1 : 0));
        }

        return dir.LengthSquared() > 1 ? Vector2.Normalize(dir) : dir;
    }

    /// <summary>Called by the platform before reading this frame's events.</summary>
    public void BeginFrame()
    {
        Keys.CopyTo(PrevKeys);
        Mouse.CopyTo(PrevMouse);
        PreviousMousePosition = MousePosition;
        foreach (var pad in Pads)
        {
            pad.Now.CopyTo(pad.Prev);
            pad.Axes.CopyTo(pad.PrevAxes);
        }
        KeyEventList.Clear();
        TypedText = "";
        MouseWheel = 0;
    }
}
