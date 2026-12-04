using System.Numerics;

namespace Motorwerk;

public readonly record struct Color(byte R, byte G, byte B, byte A = 255)
{
    public static readonly Color White = new(255, 255, 255);
    public static readonly Color Black = new(0, 0, 0);
    public static readonly Color Gray = new(128, 128, 128);
    public static readonly Color DarkGray = new(48, 48, 56);
    public static readonly Color Red = new(230, 60, 60);
    public static readonly Color Green = new(70, 200, 90);
    public static readonly Color Blue = new(60, 120, 230);
    public static readonly Color Yellow = new(250, 220, 60);
    public static readonly Color Gold = new(255, 190, 40);
    public static readonly Color Transparent = new(0, 0, 0, 0);

    /// <summary>Parses "#rrggbb" or "#rrggbbaa".</summary>
    public static Color Hex(string hex)
    {
        var b = Convert.FromHexString(hex.TrimStart('#'));
        return new(b[0], b[1], b[2], b.Length > 3 ? b[3] : (byte)255);
    }
}

public readonly record struct RectF(float X, float Y, float W, float H)
{
    public RectF(Vector2 position, Vector2 size) : this(position.X, position.Y, size.X, size.Y) { }

    public Vector2 Position => new(X, Y);
    public Vector2 Size => new(W, H);
    public Vector2 Center => new(X + W / 2, Y + H / 2);

    public bool Contains(Vector2 p) => p.X >= X && p.X < X + W && p.Y >= Y && p.Y < Y + H;
    public bool Overlaps(RectF o) => X < o.X + o.W && o.X < X + W && Y < o.Y + o.H && o.Y < Y + H;
}

/// <summary>Per-update information handed to every update system.</summary>
public readonly record struct Frame(Engine Engine, float Dt, double Time)
{
    public InputState Input => Engine.Input;
}

public delegate void UpdateSystem(World world, Frame frame);
public delegate void DrawSystem(World world, IRenderer renderer);
