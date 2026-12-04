using System.Numerics;

namespace Motorwerk;

/// <summary>A clickable button. Needs a <see cref="Transform"/> for its top-left corner.</summary>
public record Button(string Text, Vector2 Size, Action<Engine>? OnClick = null);

/// <summary>A one-line text box. Needs a <see cref="Transform"/>. Read <see cref="Value"/> any time.</summary>
public record TextInput(string Value, Vector2 Size, string Placeholder = "", int MaxLength = 24);

/// <summary>Per-world UI state and look. Change the colours via <c>world.Res&lt;UiState&gt;()</c>.</summary>
public sealed class UiState
{
    public Entity? Focused { get; set; }
    public Entity? Hovered { get; set; }
    public Color Fill { get; set; } = Color.DarkGray;
    public Color HoverFill { get; set; } = new(70, 70, 90);
    public Color FocusBorder { get; set; } = Color.Gold;
    public Color Border { get; set; } = Color.Gray;
    public Color TextColor { get; set; } = Color.White;
    public float TextSize { get; set; } = 20;
    public Font? Font { get; set; }

    /// <summary>Stops the UI reacting to input, e.g. while a controls menu waits for a key press.</summary>
    public bool Paused { get; set; }
}

/// <summary>
/// Mouse, keyboard and gamepad driven UI. The ui_up / ui_down actions move focus (top to bottom),
/// ui_confirm clicks, typing fills the focused text box. Set UiState.Paused to ignore input.
/// </summary>
public static class Ui
{
    public static void Update(World w, Frame f)
    {
        var input = f.Input;
        var ui = w.Res<UiState>();
        if (ui.Paused) return;
        var actions = f.Engine.Actions;
        var widgets = w.Query<Transform>()
            .Where(x => w.Has<Button>(x.Entity) || w.Has<TextInput>(x.Entity))
            .OrderBy(x => x.A.Position.Y).ThenBy(x => x.A.Position.X)
            .ToList();
        if (widgets.Count == 0) return;
        if (ui.Focused is { } gone && !w.Alive(gone)) ui.Focused = null;

        var hovered = widgets.FirstOrDefault(x => new RectF(x.A.Position, SizeOf(w, x.Entity) * x.A.Scale).Contains(input.MousePosition));
        ui.Hovered = hovered == default ? null : hovered.Entity;
        var click = false;
        if (input.MousePressed(MouseButton.Left))
            (ui.Focused, click) = (ui.Hovered, ui.Hovered is not null);

        var next = actions.PressedByAnyone("ui_down");
        var prev = actions.PressedByAnyone("ui_up");
        if (next || prev)
        {
            var i = widgets.FindIndex(x => x.Entity == ui.Focused);
            i = i < 0 ? (next ? 0 : widgets.Count - 1) : (i + (next ? 1 : -1) + widgets.Count) % widgets.Count;
            ui.Focused = widgets[i].Entity;
        }

        if (ui.Focused is not { } focused) return;
        click |= actions.PressedByAnyone("ui_confirm");
        if (click && w.TryGet<Button>(focused, out var button))
            button.OnClick?.Invoke(f.Engine);

        if (w.TryGet<TextInput>(focused, out var box))
        {
            var value = box.Value;
            foreach (var key in input.KeyEvents)
                if (key == Key.Backspace && value.Length > 0) value = value[..^1];
            value += input.TypedText;
            if (value.Length > box.MaxLength) value = value[..box.MaxLength];
            if (value != box.Value) w.Set(focused, box with { Value = value });
        }
    }

    public static void Draw(World w, IRenderer r)
    {
        var ui = w.Res<UiState>();
        var caretOn = Environment.TickCount64 / 500 % 2 == 0;
        foreach (var (e, t) in w.Query<Transform>())
        {
            var isBox = w.TryGet<TextInput>(e, out var box);
            var text = isBox ? (box.Value.Length > 0 ? box.Value : box.Placeholder)
                : w.TryGet<Button>(e, out var button) ? button.Text
                : null;
            if (text is null) continue;

            var rect = new RectF(t.Position, SizeOf(w, e) * t.Scale);
            var focused = ui.Focused == e;
            r.FillRect(rect, ui.Hovered == e ? ui.HoverFill : ui.Fill);
            r.StrokeRect(rect, focused ? ui.FocusBorder : ui.Border);
            var size = r.MeasureText(text, ui.TextSize, ui.Font);
            var pos = isBox
                ? new Vector2(rect.X + 10, rect.Center.Y - size.Y / 2)
                : rect.Center - size / 2;
            r.DrawText(text, pos, isBox && box.Value.Length == 0 ? ui.Border : ui.TextColor, ui.TextSize, ui.Font);
            if (isBox && focused && caretOn)
            {
                var x = box.Value.Length > 0 ? pos.X + size.X + 2 : pos.X;
                r.FillRect(new(x, rect.Center.Y - ui.TextSize / 2, 2, ui.TextSize), ui.TextColor);
            }
        }
    }

    static Vector2 SizeOf(World w, Entity e) =>
        w.TryGet<Button>(e, out var b) ? b.Size : w.TryGet<TextInput>(e, out var t) ? t.Size : Vector2.Zero;
}
