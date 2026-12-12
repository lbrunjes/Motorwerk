using System.Numerics;
using Motorwerk;

namespace Platformer;

/// <summary>
/// The level menu, over the paused game: the store's levels in play order, plus ways into the editor.
/// Up/down (or the mouse wheel) choose, confirm plays, cancel (or Start / Tab again) closes. The list scrolls to
/// keep the focused level in view.
/// </summary>
public sealed class LevelsScene(LevelStore store, int? current, Action<Level> play, Action<Level?> edit) : Scene
{
    const int Rows = 9;
    const float RowH = 42;
    static readonly RectF Panel = new(390, 70, 500, 580);
    static readonly Color PanelColor = Color.Hex("#1e2433");
    readonly List<(Entity Button, Vector2 Size)> rows = [];
    Engine engine = null!;
    string status = "";
    int scroll;

    float ListTop => Panel.Y + 70;

    public override void Enter(Engine engine)
    {
        this.engine = engine;
        var ui = World.Res<UiState>();
        ui.Fill = Color.Hex("#2a3246");
        ui.HoverFill = Color.Hex("#34405a");
        ui.Accent = Color.Hex("#3b6fd8");
        ui.TextSize = 18;
        var levels = store.List();
        if (levels.Count == 0)
        {
            status = "No levels yet. Make one in the level editor.";
        }
        foreach (var (entry, i) in levels.Select((l, i) => (l, i)))
        {
            var text = $"{entry.Name}   {entry.Width}×{entry.Height}{(entry.Id == current ? "   ● playing" : "")}";
            var size = new Vector2(Panel.W - 40, RowH - 6);
            rows.Add((World.Create(new Transform(new(Panel.X + 20, ListTop + i * RowH)), new Button(text, size, e => Choose(e, entry))), size));
        }
        var below = ListTop + Rows * RowH + 10;
        Entity? editThis = current is { } id
            ? World.Create(new Transform(new(Panel.X + 20, below)), new Button("Edit this level", new(225, 36), e => Edit(e, store.Load(id))))
            : null;
        var editNew = World.Create(new Transform(new(Panel.X + Panel.W - 245, below)), new Button("New level", new(225, 36), e => Edit(e, null)));
        ui.Focused = rows.Count > 0 ? rows[Math.Max(0, levels.FindIndex(l => l.Id == current))].Button : editThis ?? editNew;
        Layout(World);
        Draws.Insert(0, DrawPanel);
        Draws.Add(DrawOver);
        Updates.Add(Wheel);
        Updates.Add(Layout);
        Updates.Add(Close);
    }

    void Choose(Engine engine, LevelEntry entry)
    {
        if (store.Load(entry.Id) is not { } level)
        {
            status = $"Couldn't load {entry.Name}.";
            return;
        }
        engine.Scenes.Pop();
        play(level);
    }

    void Edit(Engine engine, Level? level)
    {
        engine.Scenes.Pop();
        edit(level);
    }

    int FocusedRow(World w) => w.Res<UiState>().Focused is { } f ? rows.FindIndex(r => r.Button == f) : -1;

    /// <summary>The mouse wheel moves the focus up and down the list.</summary>
    void Wheel(World w, Frame f)
    {
        if (f.Input.MouseWheel == 0 || rows.Count == 0)
        {
            return;
        }
        var row = Math.Clamp(Math.Max(0, FocusedRow(w)) - Math.Sign(f.Input.MouseWheel), 0, rows.Count - 1);
        w.Res<UiState>().Focused = rows[row].Button;
    }

    /// <summary>
    /// Scrolls so the focused level shows, and lays the rows out. Rows out of view shrink to a dot just above or
    /// below the list (under the panel's edges), so they keep their order for up/down but can't be clicked.
    /// </summary>
    void Layout(World w, Frame f) => Layout(w);

    void Layout(World w)
    {
        if (FocusedRow(w) is var focused and >= 0)
        {
            scroll = Math.Clamp(scroll, focused - Rows + 1, focused);
        }
        scroll = Math.Clamp(scroll, 0, Math.Max(0, rows.Count - Rows));
        for (var i = 0; i < rows.Count; i++)
        {
            var (button, size) = rows[i];
            var visible = i >= scroll && i < scroll + Rows;
            var y = visible ? ListTop + (i - scroll) * RowH : i < scroll ? ListTop - 8 + i * 0.01f : ListTop + Rows * RowH - 4 + i * 0.01f;
            w.Set(button, w.Get<Transform>(button) with { Position = new(Panel.X + 20, y) });
            w.Set(button, w.Get<Button>(button) with { Size = visible ? size : new(1, 1) });
        }
    }

    void Close(World w, Frame f)
    {
        var a = f.Engine.Actions;
        if (a.PressedByAnyone("ui_cancel") || a.PressedByAnyone("start") || a.Pressed("k1_menu"))
        {
            f.Engine.Scenes.Pop();
        }
    }

    void DrawPanel(World w, IRenderer r)
    {
        r.FillRect(new RectF(0, 0, 1280, 720), new Color(5, 8, 20, 153));
        r.FillRect(Panel, PanelColor);
        r.StrokeRect(Panel, Color.Hex("#3a4560"));
    }

    /// <summary>The title, covers for the shrunken rows, scroll marks and the hint.</summary>
    void DrawOver(World w, IRenderer r)
    {
        var listBottom = ListTop + Rows * RowH;
        r.FillRect(new RectF(Panel.X + 1, ListTop - 12, Panel.W - 2, 10), PanelColor);
        r.FillRect(new RectF(Panel.X + 1, listBottom - 6, Panel.W - 2, 10), PanelColor);
        r.DrawText("Select level", new(Panel.X + 20, Panel.Y + 16), Color.White, 26);
        if (status != "")
        {
            r.DrawText(status, new(Panel.X + 20, Panel.Y + 50), Color.Hex("#f0b04a"), 14);
        }
        var dim = new Color(139, 150, 176);
        if (scroll > 0)
        {
            r.DrawText("▲ more", new(Panel.X + Panel.W - 80, Panel.Y + 24), dim, 13);
        }
        if (scroll + Rows < rows.Count)
        {
            r.DrawText("▼ more", new(Panel.X + Panel.W - 80, listBottom - 4), dim, 13);
        }
        const string hint = "{ui_up}{ui_down} choose   {ui_confirm} play   {ui_cancel} close";
        var hw = Icons.MeasureText(engine, hint, 15).X;
        Icons.DrawText(w, r, hint, new(Panel.X + Panel.W / 2 - hw / 2, Panel.Y + Panel.H - 34), dim, 15);
    }
}
