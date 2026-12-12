using System.Numerics;
using Motorwerk;

namespace Inheritance;

/// <summary>A keyboard/gamepad list for the custom-drawn overlays: up/down to move (wrapping), scrolls a window.</summary>
public sealed class MenuList
{
    public int Index { get; set; }
    public int Top { get; private set; }

    /// <summary>Moves the highlight; returns true when ui_confirm was pressed on an entry.</summary>
    public bool Update(Engine engine, int count, int visible)
    {
        if (count == 0)
        {
            Index = 0;
            return false;
        }
        var actions = engine.Actions;
        if (actions.PressedByAnyone("ui_down"))
        {
            Index = (Index + 1) % count;
        }
        if (actions.PressedByAnyone("ui_up"))
        {
            Index = (Index - 1 + count) % count;
        }
        Index = Math.Clamp(Index, 0, count - 1);
        if (Index < Top)
        {
            Top = Index;
        }
        if (Index >= Top + visible)
        {
            Top = Index - visible + 1;
        }
        Top = Math.Clamp(Top, 0, Math.Max(0, count - visible));
        return actions.PressedByAnyone("ui_confirm");
    }

    /// <summary>Draws the visible entries, highlighting the current one.</summary>
    public void Draw(IRenderer r, IReadOnlyList<string> entries, Vector2 at, float width, float rowHeight, int visible, float size = 18)
    {
        for (var i = Top; i < Math.Min(entries.Count, Top + visible); i++)
        {
            var y = at.Y + (i - Top) * rowHeight;
            var selected = i == Index;
            if (selected)
            {
                r.FillRect(new RectF(at.X - 6, y - 2, width, rowHeight - 2), new Color(90, 230, 255, 50));
                r.StrokeRect(new RectF(at.X - 6, y - 2, width, rowHeight - 2), Gfx.Cyan);
            }
            r.DrawText(entries[i], new Vector2(at.X, y + 2), selected ? Color.White : Color.Hex("#c8c8d0"), size);
        }
        if (Top > 0)
        {
            r.DrawText("▲", new Vector2(at.X + width - 24, at.Y - 18), Gfx.Dim, 14);
        }
        if (Top + visible < entries.Count)
        {
            r.DrawText("▼", new Vector2(at.X + width - 24, at.Y + visible * rowHeight), Gfx.Dim, 14);
        }
    }
}
