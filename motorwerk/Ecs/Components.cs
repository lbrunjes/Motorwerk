using System.Numerics;

namespace Motorwerk;

// Built-in components. Positions are the top-left corner in screen pixels.

public record Transform(Vector2 Position, float Rotation = 0, float Scale = 1);

public record Velocity(Vector2 Value);

/// <summary>A solid (or outlined) rectangle: the quickest way to see something on screen.</summary>
public record Box(Vector2 Size, Color Color, bool Filled = true, int Layer = 0);

public record Sprite(SpriteSheet Sheet, int Frame = 0, bool FlipX = false, int Layer = 0);

public record Animator(string Current, float Time = 0)
{
    /// <summary>Switches animation, restarting it only if it actually changed.</summary>
    public Animator Play(string name) => name == Current ? this : new(name);
}

/// <summary>On-screen text. A null font uses the engine default font.</summary>
public record Label(string Value, Color Color, float Size = 16, Font? Font = null, int Layer = 0);
