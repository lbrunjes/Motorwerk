using System.Numerics;

namespace Motorwerk;

/// <summary>
/// Shows the controller button bound to an action, e.g. <c>new Icon("jump")</c>; needs a <see cref="Transform"/>
/// for its top-left corner. It follows rebinding. While that player has no controller plugged in, or the action
/// has no controller binding, it shows the key's name in brackets (e.g. "[Space]") instead.
/// </summary>
public record Icon(string Action, int Player = 0, float Size = 32, int Layer = 0);

/// <summary>Lets the draw systems reach the engine's actions and assets. Engine.Draw fills it in for each scene.</summary>
sealed class IconSource
{
    public Engine? Engine { get; set; }
}

/// <summary>
/// Controller button icons in the Xbox layout (A, B, X, Y, LB, RT, D-pad, sticks...), drawn from the engine's
/// assets/pad/buttons.png, so every game shows buttons the same way.
/// Label, Button and Checkbox text can hold them too:
/// <list type="bullet">
/// <item>"Press {jump} to jump" shows the button bound to the action "jump" for player 1;</item>
/// <item>"{Pad.South}", "{Pad.LeftShoulder}", "{Pad.LeftX+}", "{Pad.RightTrigger+}" show that button, as bindings are written;</item>
/// <item>"{Pad.DPad}", "{Pad.LStick}" and "{Pad.RStick}" show the whole D-pad or stick (for "move").</item>
/// </list>
/// An action shows its key's name in brackets ("[Space]") while no controller is plugged in, or when it has no
/// controller binding; anything else in braces is drawn as written.
/// </summary>
public static class Icons
{
    public const string SheetPath = "pad/buttons.png";
    public const int CellSize = 64;

    /// <summary>How big an icon in text is, compared with the text's line height. It is centred on the line.</summary>
    public const float TextScale = 1.4f;

    /// <summary>The icons for a whole D-pad or stick, after the 25 single-button icons.</summary>
    static readonly string[] Wholes = ["Pad.DPad", "Pad.LStick", "Pad.RStick"];

    /// <summary>The engine's button icons, as a sprite sheet whose frames <see cref="FrameOf"/> numbers.</summary>
    public static SpriteSheet Sheet(Engine engine) => engine.Assets.Sheet(SheetPath, CellSize, CellSize);

    /// <summary>The sheet frame for a controller binding, or null for keys and mouse buttons.</summary>
    public static int? FrameOf(Binding binding) => binding switch
    {
        PadBinding p => (int)p.Button,
        AxisBinding { Axis: PadAxis.LeftTrigger } => 23,
        AxisBinding { Axis: PadAxis.RightTrigger } => 24,
        AxisBinding a => 15 + (int)a.Axis * 2 + (a.Sign > 0 ? 1 : 0),
        _ => null,
    };

    /// <summary>The size of text that may hold icons. Icons are <see cref="TextScale"/> times the line height and stick out above and below it.</summary>
    public static Vector2 MeasureText(Engine engine, string text, float size = 16, Font? font = null) =>
        Layout(engine, engine.Renderer, text, size, font).Size;

    /// <summary>Draws text that may hold icons, with its top-left corner at <paramref name="position"/>.</summary>
    public static void DrawText(World world, IRenderer r, string text, Vector2 position, Color color, float size = 16, Font? font = null)
    {
        if (world.Res<IconSource>().Engine is not { } engine)
        {
            r.DrawText(text, position, color, size, font);
            return;
        }
        var (pieces, box) = Layout(engine, r, text, size, font);
        foreach (var (piece, frame, x) in pieces)
        {
            if (frame >= 0)
            {
                var icon = box.Y * TextScale;
                DrawFrame(engine, r, frame, new RectF(position.X + x, position.Y + (box.Y - icon) / 2, icon, icon));
            }
            else if (piece.Length > 0)
            {
                r.DrawText(piece, position + new Vector2(x, 0), color, size, font);
            }
        }
    }

    /// <summary>The draw system for <see cref="Icon"/> components; scenes run it by default.</summary>
    public static void Draw(World w, IRenderer r)
    {
        if (w.Res<IconSource>().Engine is not { } engine)
        {
            return;
        }
        foreach (var (_, t, icon) in w.Query<Transform, Icon>().OrderBy(x => x.B.Layer))
        {
            var size = icon.Size * t.Scale;
            var (frame, name) = Shown(engine, icon.Action, icon.Player);
            if (frame is { } f)
            {
                DrawFrame(engine, r, f, new RectF(t.Position, new(size, size)));
            }
            else if (name is not null)
            {
                r.DrawText(name, t.Position, Color.White, size * 0.6f);
            }
        }
    }

    internal static Vector2 MeasureText(World world, IRenderer r, string text, float size, Font? font) =>
        world.Res<IconSource>().Engine is { } engine ? Layout(engine, r, text, size, font).Size : r.MeasureText(text, size, font);

    static void DrawFrame(Engine engine, IRenderer r, int frame, RectF dest)
    {
        var sheet = Sheet(engine);
        if (sheet.Frames.Count == 0)
        {
            return;
        }
        // A missing sheet is replaced by a one-frame stand-in, so wrap the frame number.
        var source = sheet.Frames[frame % sheet.Frames.Count];
        r.DrawTexture(sheet.Texture, source, dest);
    }

    /// <summary>Splits text into plain pieces and icons (Frame >= 0), each with its x offset, plus the total size.</summary>
    static (List<(string Text, int Frame, float X)> Pieces, Vector2 Size) Layout(Engine engine, IRenderer r, string text, float size, Font? font)
    {
        if (!text.Contains('{'))
        {
            return ([(text, -1, 0)], r.MeasureText(text, size, font));
        }
        var line = r.MeasureText("Ag", size, font).Y;
        var pieces = new List<(string Text, int Frame, float X)>();
        var x = 0f;
        var start = 0;
        while (start < text.Length)
        {
            var open = text.IndexOf('{', start);
            var close = open < 0 ? -1 : text.IndexOf('}', open + 1);
            var end = close < 0 ? text.Length : open;
            if (end > start)
            {
                var plain = text[start..end];
                pieces.Add((plain, -1, x));
                x += r.MeasureText(plain, size, font).X;
            }
            if (close < 0)
            {
                break;
            }
            var (frame, name) = Resolve(engine, text[(open + 1)..close]);
            if (frame is { } icon)
            {
                pieces.Add(("", icon, x));
                x += line * TextScale;
            }
            else
            {
                var shown = name ?? text[open..(close + 1)];
                pieces.Add((shown, -1, x));
                x += r.MeasureText(shown, size, font).X;
            }
            start = close + 1;
        }
        return (pieces, new(x, line));
    }

    /// <summary>What a {token} shows: an icon frame, a binding's name, or (null, null) to leave it as written.</summary>
    static (int? Frame, string? Name) Resolve(Engine engine, string token)
    {
        if (Array.IndexOf(Wholes, token) is var whole and >= 0)
        {
            return (25 + whole, null);
        }
        if (token.StartsWith("Pad."))
        {
            try
            {
                return (FrameOf(Binding.Parse(token)), null);
            }
            catch (ArgumentException)
            {
                return (null, null);
            }
        }
        return engine.Actions.Names.Contains(token) ? Shown(engine, token, 0) : (null, null);
    }

    /// <summary>
    /// How an action is shown to a player: its controller icon while their pad is plugged in, otherwise the name of
    /// its key (or mouse button) in brackets, so players on a keyboard see what to press.
    /// </summary>
    static (int? Frame, string? Name) Shown(Engine engine, string action, int player)
    {
        var bindings = engine.Actions.BindingsFor(action, player);
        var padIn = player is >= 0 and < InputState.MaxPads && engine.Input.Pads[player].Connected;
        if (padIn && bindings.Select(FrameOf).FirstOrDefault(f => f is not null) is { } frame)
        {
            return (frame, null);
        }
        var shown = bindings.FirstOrDefault(b => b.IsKeyboard) ?? bindings.FirstOrDefault();
        return (null, shown is null ? null : $"[{shown.Label}]");
    }
}
