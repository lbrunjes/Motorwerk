using System.Numerics;

namespace Motorwerk;

/// <summary>A clickable button. Needs a <see cref="Transform"/> for its top-left corner.</summary>
public record Button(string Text, Vector2 Size, Action<Engine>? OnClick = null);

/// <summary>A one-line text box. Needs a <see cref="Transform"/>. Read <see cref="Value"/> any time.</summary>
public record TextInput(string Value, Vector2 Size, string Placeholder = "", int MaxLength = 24);

/// <summary>A tick box with a label. Click (or ui_confirm) toggles <see cref="Checked"/> and calls OnChange.</summary>
public record Checkbox(string Text, Vector2 Size, bool Checked = false, Action<Engine, bool>? OnChange = null);

/// <summary>
/// A bar to drag between <see cref="Min"/> and <see cref="Max"/>; ui_left / ui_right nudge it when focused.
/// <see cref="Step"/> snaps the value (0 = smooth, nudges move 5%). Shows "Label: value" on the bar.
/// </summary>
public record Slider(float Value, Vector2 Size, float Min = 0, float Max = 1, float Step = 0, string Label = "",
    Action<Engine, float>? OnChange = null);

/// <summary>
/// A select list: shows the chosen option; click (or ui_confirm) opens the list below it. Pick with the
/// mouse or ui_up / ui_down + ui_confirm; ui_cancel or clicking elsewhere closes it unchanged.
/// </summary>
public record Dropdown(IReadOnlyList<string> Options, Vector2 Size, int Selected = 0, Action<Engine, int>? OnChange = null)
{
    public bool Open { get; init; }
    /// <summary>The option the keyboard or mouse is on while the list is open.</summary>
    public int Highlight { get; init; }
    public string SelectedText => Selected >= 0 && Selected < Options.Count ? Options[Selected] : "";
}

/// <summary>Per-world UI state and look. Change the colours via <c>world.Res&lt;UiState&gt;()</c>.</summary>
public sealed class UiState
{
    public Entity? Focused { get; set; }
    public Entity? Hovered { get; set; }
    /// <summary>The slider being dragged with the mouse.</summary>
    public Entity? Dragging { get; set; }
    public Color Fill { get; set; } = Color.DarkGray;
    public Color HoverFill { get; set; } = new(70, 70, 90);
    public Color FocusBorder { get; set; } = Color.Gold;
    public Color Border { get; set; } = Color.Gray;
    public Color TextColor { get; set; } = Color.White;
    /// <summary>Tick marks, the filled part of sliders and the open list's highlight.</summary>
    public Color Accent { get; set; } = new(60, 110, 200);
    public float TextSize { get; set; } = 20;
    public Font? Font { get; set; }

    /// <summary>Stops the UI reacting to input, e.g. while a controls menu waits for a key press.</summary>
    public bool Paused { get; set; }

    /// <summary>
    /// True while a dropdown's list is open, and on the frame it closes. ui_cancel (Escape / B) closes the
    /// list, so check this before treating the same key as your own "back".
    /// </summary>
    public bool ListOpen { get; internal set; }
}

/// <summary>
/// Mouse, keyboard and gamepad driven UI. The ui_up / ui_down actions move focus (top to bottom),
/// ui_confirm clicks, ui_left / ui_right nudge sliders, ui_cancel closes an open dropdown, and typing
/// fills the focused text box. Set UiState.Paused to ignore input.
/// </summary>
public static class Ui
{
    public static void Update(World w, Frame f)
    {
        var input = f.Input;
        var ui = w.Res<UiState>();
        if (ui.Paused) return;
        ui.ListOpen = false;
        var actions = f.Engine.Actions;
        var widgets = w.Query<Transform>()
            .Where(x => SizeOf(w, x.Entity) != Vector2.Zero)
            .OrderBy(x => x.A.Position.Y).ThenBy(x => x.A.Position.X)
            .ToList();
        if (widgets.Count == 0) return;
        if (ui.Focused is { } gone && !w.Alive(gone)) ui.Focused = null;

        // An open dropdown takes all input until it closes.
        foreach (var (e, t) in widgets)
        {
            if (w.TryGet<Dropdown>(e, out var open) && open.Open)
            {
                ui.ListOpen = true;
                UpdateOpenDropdown(w, f, e, t, open);
                return;
            }
        }

        var hovered = widgets.FirstOrDefault(x => new RectF(x.A.Position, SizeOf(w, x.Entity) * x.A.Scale).Contains(input.MousePosition));
        ui.Hovered = hovered == default ? null : hovered.Entity;
        var click = false;
        if (input.MousePressed(MouseButton.Left))
        {
            (ui.Focused, click) = (ui.Hovered, ui.Hovered is not null);
            if (ui.Hovered is { } h && w.Has<Slider>(h)) (ui.Dragging, click) = (h, false);
        }
        if (!input.MouseHeld(MouseButton.Left)) ui.Dragging = null;
        if (ui.Dragging is { } dragged && w.TryGet<Slider>(dragged, out var dragging))
        {
            var t = w.Get<Transform>(dragged);
            var along = Math.Clamp((input.MousePosition.X - t.Position.X) / (dragging.Size.X * t.Scale), 0, 1);
            SetSlider(w, f.Engine, dragged, dragging, dragging.Min + along * (dragging.Max - dragging.Min));
        }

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
        if (click && w.TryGet<Checkbox>(focused, out var box))
        {
            w.Set(focused, box with { Checked = !box.Checked });
            box.OnChange?.Invoke(f.Engine, !box.Checked);
        }
        if (click && w.TryGet<Dropdown>(focused, out var dropdown))
            w.Set(focused, dropdown with { Open = true, Highlight = Math.Max(0, dropdown.Selected) });

        if (w.TryGet<Slider>(focused, out var slider))
        {
            var nudge = (actions.PressedByAnyone("ui_right") ? 1 : 0) - (actions.PressedByAnyone("ui_left") ? 1 : 0);
            var step = slider.Step > 0 ? slider.Step : (slider.Max - slider.Min) * 0.05f;
            if (nudge != 0) SetSlider(w, f.Engine, focused, slider, slider.Value + nudge * step);
        }

        if (w.TryGet<TextInput>(focused, out var text))
        {
            var value = text.Value;
            foreach (var key in input.KeyEvents)
                if (key == Key.Backspace && value.Length > 0) value = value[..^1];
            value += input.TypedText;
            if (value.Length > text.MaxLength) value = value[..text.MaxLength];
            if (value != text.Value) w.Set(focused, text with { Value = value });
        }
    }

    static void UpdateOpenDropdown(World w, Frame f, Entity e, Transform t, Dropdown d)
    {
        var (input, actions) = (f.Input, f.Engine.Actions);
        var row = d.Size * t.Scale;
        var under = (int)MathF.Floor((input.MousePosition.Y - t.Position.Y) / row.Y) - 1; // option under the mouse, -1 = the box itself
        var overList = input.MousePosition.X >= t.Position.X && input.MousePosition.X < t.Position.X + row.X && under >= 0 && under < d.Options.Count;
        var highlight = overList && input.MousePosition != input.PreviousMousePosition ? under : d.Highlight;
        if (actions.PressedByAnyone("ui_down")) highlight = Math.Min(highlight + 1, d.Options.Count - 1);
        if (actions.PressedByAnyone("ui_up")) highlight = Math.Max(highlight - 1, 0);

        int? chosen = actions.PressedByAnyone("ui_confirm") ? highlight
            : input.MousePressed(MouseButton.Left) && overList ? under
            : null;
        var close = chosen is not null || actions.PressedByAnyone("ui_cancel") || input.MousePressed(MouseButton.Left);
        w.Set(e, d with { Open = !close, Highlight = highlight, Selected = chosen ?? d.Selected });
        if (chosen is { } pick && pick != d.Selected) d.OnChange?.Invoke(f.Engine, pick);
    }

    static void SetSlider(World w, Engine engine, Entity e, Slider s, float value)
    {
        if (s.Step > 0) value = s.Min + MathF.Round((value - s.Min) / s.Step) * s.Step;
        value = Math.Clamp(value, Math.Min(s.Min, s.Max), Math.Max(s.Min, s.Max));
        if (value == s.Value) return;
        w.Set(e, s with { Value = value });
        s.OnChange?.Invoke(engine, value);
    }

    public static void Draw(World w, IRenderer r)
    {
        var ui = w.Res<UiState>();
        var caretOn = Environment.TickCount64 / 500 % 2 == 0;
        var openLists = new List<(Transform T, Dropdown D)>();
        foreach (var (e, t) in w.Query<Transform>())
        {
            var size = SizeOf(w, e);
            if (size == Vector2.Zero) continue;
            var rect = new RectF(t.Position, size * t.Scale);
            var focused = ui.Focused == e;
            var border = focused ? ui.FocusBorder : ui.Border;

            if (w.TryGet<Checkbox>(e, out var check))
            {
                // A square box on the left, the label after it.
                var side = Math.Min(rect.H - 8, 28);
                var square = new RectF(rect.X + 4, rect.Center.Y - side / 2, side, side);
                r.FillRect(square, ui.Hovered == e ? ui.HoverFill : ui.Fill);
                r.StrokeRect(square, border);
                if (check.Checked) r.FillRect(new(square.X + 5, square.Y + 5, square.W - 10, square.H - 10), ui.Accent);
                var label = Icons.MeasureText(w, r, check.Text, ui.TextSize, ui.Font);
                Icons.DrawText(w, r, check.Text, new(square.X + side + 10, rect.Center.Y - label.Y / 2), ui.TextColor, ui.TextSize, ui.Font);
                if (focused) r.StrokeRect(rect, border);
                continue;
            }

            r.FillRect(rect, ui.Hovered == e ? ui.HoverFill : ui.Fill);
            if (w.TryGet<Slider>(e, out var slider))
            {
                // The bar fills up to the value, with a knob; "Label: value" sits on top.
                var along = slider.Max == slider.Min ? 0 : Math.Clamp((slider.Value - slider.Min) / (slider.Max - slider.Min), 0, 1);
                r.FillRect(new(rect.X, rect.Y, rect.W * along, rect.H), ui.Accent);
                r.FillRect(new(rect.X + rect.W * along - 2, rect.Y, 4, rect.H), ui.TextColor);
                var value = slider.Step >= 1 ? slider.Value.ToString("0") : slider.Value.ToString("0.##");
                var shown = slider.Label.Length > 0 ? $"{slider.Label}: {value}" : value;
                r.DrawText(shown, rect.Center - r.MeasureText(shown, ui.TextSize, ui.Font) / 2, ui.TextColor, ui.TextSize, ui.Font);
                r.StrokeRect(rect, border);
                continue;
            }

            r.StrokeRect(rect, border);
            if (w.TryGet<Dropdown>(e, out var dropdown))
            {
                var chosen = r.MeasureText(dropdown.SelectedText, ui.TextSize, ui.Font);
                r.DrawText(dropdown.SelectedText, new(rect.X + 10, rect.Center.Y - chosen.Y / 2), ui.TextColor, ui.TextSize, ui.Font);
                var arrow = dropdown.Open ? "▲" : "▼";
                var arrowSize = r.MeasureText(arrow, ui.TextSize, ui.Font);
                r.DrawText(arrow, new(rect.X + rect.W - arrowSize.X - 10, rect.Center.Y - arrowSize.Y / 2), ui.TextColor, ui.TextSize, ui.Font);
                if (dropdown.Open) openLists.Add((t, dropdown));
                continue;
            }

            var isBox = w.TryGet<TextInput>(e, out var box);
            var text = isBox ? (box.Value.Length > 0 ? box.Value : box.Placeholder) : w.Get<Button>(e).Text;
            // Typed text is drawn as written; button text may hold {action} icons.
            var textSize = isBox ? r.MeasureText(text, ui.TextSize, ui.Font) : Icons.MeasureText(w, r, text, ui.TextSize, ui.Font);
            var pos = isBox
                ? new Vector2(rect.X + 10, rect.Center.Y - textSize.Y / 2)
                : rect.Center - textSize / 2;
            if (isBox)
            {
                r.DrawText(text, pos, box.Value.Length == 0 ? ui.Border : ui.TextColor, ui.TextSize, ui.Font);
            }
            else
            {
                Icons.DrawText(w, r, text, pos, ui.TextColor, ui.TextSize, ui.Font);
            }
            if (isBox && focused && caretOn)
            {
                var x = box.Value.Length > 0 ? pos.X + textSize.X + 2 : pos.X;
                r.FillRect(new(x, rect.Center.Y - ui.TextSize / 2, 2, ui.TextSize), ui.TextColor);
            }
        }

        // Open lists go on top of everything else.
        foreach (var (t, d) in openLists)
        {
            var row = d.Size * t.Scale;
            for (var i = 0; i < d.Options.Count; i++)
            {
                var item = new RectF(t.Position.X, t.Position.Y + row.Y * (i + 1), row.X, row.Y);
                r.FillRect(item, i == d.Highlight ? ui.Accent : ui.Fill);
                r.StrokeRect(item, ui.Border);
                var size = r.MeasureText(d.Options[i], ui.TextSize, ui.Font);
                r.DrawText(d.Options[i], new(item.X + 10, item.Center.Y - size.Y / 2), ui.TextColor, ui.TextSize, ui.Font);
            }
        }
    }

    static Vector2 SizeOf(World w, Entity e) =>
        w.TryGet<Button>(e, out var b) ? b.Size
        : w.TryGet<TextInput>(e, out var t) ? t.Size
        : w.TryGet<Checkbox>(e, out var c) ? c.Size
        : w.TryGet<Slider>(e, out var s) ? s.Size
        : w.TryGet<Dropdown>(e, out var d) ? d.Size
        : Vector2.Zero;
}
