using System.Numerics;
using Motorwerk;

namespace Inheritance;

/// <summary>Sprite-sheet drawing helpers shared by the scenes. Every image in the game comes from a sheet.</summary>
public static class Gfx
{
    public static Engine Engine => Session.Engine ?? throw new InvalidOperationException("No engine.");

    /// <summary>A 32×32 grid sheet from assets/sheets/.</summary>
    public static SpriteSheet Sheet(string name) => Engine.Assets.Sheet("sheets/" + name, Sheets.Cell, Sheets.Cell);

    public static SpriteSheet Sheet(string name, int w, int h) => Engine.Assets.Sheet("sheets/" + name, w, h);

    /// <summary>Item icons: one frame per item def, sized to the item's footprint.</summary>
    public static SpriteSheet ItemSheet => Engine.Assets.Sheet("sheets/items.png", "sheets/items.json");

    public static void Frame(IRenderer r, SpriteSheet sheet, int frame, RectF dest, bool flip = false)
    {
        if (frame >= 0 && frame < sheet.Frames.Count)
        {
            r.DrawTexture(sheet.Texture, sheet.Frames[frame], dest, 0, flip);
        }
    }

    public static void Frame(IRenderer r, string sheet, int frame, RectF dest) => Frame(r, Sheet(sheet), frame, dest);

    /// <summary>Draws a person (layered sheets) or a drone with its feet at a point, scaled.</summary>
    public static void Person(IRenderer r, Look? look, string model, int gear, int direction, int pose, Vector2 feet, float scale)
    {
        var size = Sheets.Cell * scale;
        var dest = new RectF(feet.X - size / 2, feet.Y - size * 30 / 32, size, size);
        if (model != "")
        {
            var row = Math.Max(0, Array.IndexOf(Sheets.DroneModels, model)) * Sheets.DroneMarks;
            Frame(r, Sheets.Drones, Sheets.Frame(row, direction, pose), dest);
            return;
        }
        foreach (var (sheet, frame) in (look ?? Look.Default).Layers(direction, pose, gear))
        {
            Frame(r, sheet, frame, dest);
        }
    }

    public static void Item(IRenderer r, string defId, RectF dest)
    {
        var frame = Book.Current.ItemFrame(defId);
        Frame(r, ItemSheet, frame, dest);
    }

    /// <summary>A translucent panel with a border, for menus and the HUD.</summary>
    public static void Panel(IRenderer r, RectF rect, Color? fill = null, Color? border = null)
    {
        r.FillRect(rect, fill ?? new Color(12, 10, 24, 225));
        r.StrokeRect(rect, border ?? Color.Hex("#5ae6ff"));
    }

    public static void Bar(IRenderer r, RectF rect, float fraction, Color color)
    {
        r.FillRect(rect, new Color(0, 0, 0, 180));
        r.FillRect(new RectF(rect.X + 1, rect.Y + 1, Math.Max(0, (rect.W - 2) * Math.Clamp(fraction, 0, 1)), rect.H - 2), color);
    }

    /// <summary>Text with {action} controller icons, the engine's way.</summary>
    public static void Text(World w, IRenderer r, string text, Vector2 at, Color color, float size = 16) =>
        Icons.DrawText(w, r, text, at, color, size);

    /// <summary>Word-wraps text to a pixel width.</summary>
    public static List<string> Wrap(string text, float width, float size)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            var line = "";
            foreach (var word in paragraph.Split(' '))
            {
                var attempt = line == "" ? word : line + " " + word;
                if (Engine.Renderer.MeasureText(attempt, size).X > width && line != "")
                {
                    lines.Add(line);
                    line = word;
                }
                else
                {
                    line = attempt;
                }
            }
            lines.Add(line);
        }
        return lines;
    }

    public static readonly Color Cyan = Color.Hex("#5ae6ff");
    public static readonly Color Pink = Color.Hex("#ff4fa3");
    public static readonly Color Amber = Color.Hex("#ffd166");
    public static readonly Color Dim = Color.Hex("#8a8f99");
    public static readonly Color Danger = Color.Hex("#ff3355");
    public static readonly Color Good = Color.Hex("#7dff9a");

    /// <summary>Colour per co-op pad, so each player can find their drone.</summary>
    public static readonly Color[] PadColors =
        [Color.Hex("#ffffff"), Color.Hex("#ff4fa3"), Color.Hex("#36e0ff"), Color.Hex("#7dff9a"), Color.Hex("#ffd166"), Color.Hex("#c070ff"), Color.Hex("#ff9a3c"), Color.Hex("#40e0e0")];
}
