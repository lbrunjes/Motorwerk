namespace Motorwerk;

// Values match SDL scancodes (physical key positions), so the platform layer can cast directly.
public enum Key
{
    A = 4, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    Num1 = 30, Num2, Num3, Num4, Num5, Num6, Num7, Num8, Num9, Num0,
    Return = 40, Escape, Backspace, Tab, Space,
    Minus = 45, Equals, LeftBracket, RightBracket, Backslash,
    Semicolon = 51, Apostrophe, Grave, Comma, Period, Slash,
    F1 = 58, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    Insert = 73, Home, PageUp, Delete, End, PageDown,
    Right = 79, Left, Down, Up,
    LeftCtrl = 224, LeftShift, LeftAlt, RightCtrl = 228, RightShift, RightAlt,
}

// Values match SDL gamepad buttons. South/East/West/North are A/B/X/Y on an Xbox pad.
public enum PadButton
{
    South, East, West, North, Back, Guide, Start, LeftStick, RightStick,
    LeftShoulder, RightShoulder, DPadUp, DPadDown, DPadLeft, DPadRight,
}

public enum PadAxis { LeftX, LeftY, RightX, RightY, LeftTrigger, RightTrigger }

public enum MouseButton { Left = 1, Middle = 2, Right = 3 }
