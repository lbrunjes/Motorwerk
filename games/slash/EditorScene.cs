using System.Numerics;
using Motorwerk;

namespace Slash;

/// <summary>How the editor paints: one tile at a time, a rectangle, a whole patch, or picking up a brush.</summary>
enum Tool { Pen, Box, Fill, Pick }

/// <summary>Something on the editor's toolbar: where it is, what it says when the mouse is on it, and what a click does.</summary>
record BarItem(RectF Rect, string Tip, Action<Engine> Click, bool Selected, Action<IRenderer, Vector2> Icon);

/// <summary>
/// The level editor: move a cursor over the tile grid and paint tiles, monsters and power-ups with the chosen brush
/// and tool. Works with a keyboard, a gamepad or a mouse; everything on the toolbar can be clicked. The level grows
/// to the right as the cursor goes past its end. Back opens the level info panel (name, author, scenery, test, exit).
/// Testing and exiting save every level to the settings file.
/// </summary>
sealed class EditorScene(int index) : Scene(defaults: false)
{
    const float C = Level.Cell;
    const float Bar = 60; // height of the toolbar
    const float Slot = 44; // width of each toolbar slot
    const int MaxUndo = 60;

    List<LevelData> levels = null!;
    Scenery scenery = null!;
    Dictionary<char, SpriteSheet> sprites = null!;
    Vector2 screen;
    int cx, cy;
    int brush;
    Tool tool;
    (int X, int Y)? anchor; // where a box drag started
    float camX, time, repeat, messageTime;
    (int X, int Y) lastStep;
    string message = "";
    string? tip; // what the mouse is pointing at on the toolbar
    readonly List<LevelData> undo = [];

    public Level Level { get; private set; } = null!;

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#1b2838");
        screen = engine.ScreenSize;
        levels = LevelStore.Load(engine);
        sprites = Art.LoadMonsters(engine);
        Level = new Level(levels[Math.Clamp(index, 0, levels.Count - 1)]);
        Rescenery();
        var start = Level.StartPosition(new(C, C));
        (cx, cy) = ((int)(start.X / C), (int)(start.Y / C));
        camX = MathF.Max(0, cx * C - screen.X / 3);
        Updates.Add(Edit);
        Draws.Add(Draw);
    }

    /// <summary>Remakes the background after the name or theme changes (the name seeds the noise).</summary>
    void Rescenery() => scenery = new Scenery(Level.Name, Level.Theme);

    /// <summary>Called by the info panel as its fields change.</summary>
    public void SetInfo(string name, string author, string theme)
    {
        Level.Name = name.Trim().Length > 0 ? name.Trim() : Level.Name;
        Level.Author = author.Trim();
        Level.Theme = theme;
        Rescenery();
    }

    void Edit(World w, Frame f)
    {
        var engine = f.Engine;
        var a = engine.Actions;
        var input = f.Input;
        time += f.Dt;
        messageTime -= f.Dt;
        if (a.PressedByAnyone("back"))
        {
            OpenInfo(engine);
            return;
        }

        // keyboard or pad: step the cursor, repeating while held
        var dir = a.Direction(0, "left", "right", "up", "down");
        var step = (X: MathF.Abs(dir.X) > 0.4f ? Math.Sign(dir.X) : 0, Y: MathF.Abs(dir.Y) > 0.4f ? Math.Sign(dir.Y) : 0);
        if (step != (0, 0))
        {
            repeat -= f.Dt;
            if (step != lastStep || repeat <= 0)
            {
                MoveCursor(cx + step.X, cy + step.Y);
                repeat = step != lastStep ? 0.3f : 0.06f;
            }
        }
        lastStep = step;

        // the mouse: point at the grid to move the cursor, or click the toolbar
        var mouse = input.MousePosition;
        var overBar = ToolBar().Contains(mouse);
        var hovered = BarItems().FirstOrDefault(i => i.Rect.Contains(mouse));
        tip = hovered?.Tip;
        if (input.MousePosition != input.PreviousMousePosition && !overBar)
        {
            MoveCursor((int)MathF.Floor((mouse.X + camX) / C), (int)MathF.Floor(mouse.Y / C));
        }
        if (hovered is not null && input.MousePressed(MouseButton.Left))
        {
            hovered.Click(engine);
            return;
        }

        if (a.Pressed("prev", 0))
        {
            brush = (brush + Tiles.Palette.Length - 1) % Tiles.Palette.Length;
        }
        if (a.Pressed("next", 0))
        {
            brush = (brush + 1) % Tiles.Palette.Length;
        }
        if (a.Pressed("tool", 0))
        {
            tool = (Tool)(((int)tool + 1) % Enum.GetValues<Tool>().Length);
        }
        if (a.Pressed("undo", 0))
        {
            Undo();
        }

        var held = a.Held("jump", 0) || (!overBar && input.MouseHeld(MouseButton.Left));
        var pressed = a.Pressed("jump", 0) || (!overBar && input.MousePressed(MouseButton.Left));
        var released = a.Released("jump", 0) || input.MouseReleased(MouseButton.Left);
        var code = Tiles.Palette[brush].Code;
        if (pressed && tool != Tool.Pick)
        {
            Remember();
        }
        switch (tool)
        {
            case Tool.Pen when held:
                Level.Set(cx, cy, code);
                break;
            case Tool.Box when pressed:
                anchor = (cx, cy);
                break;
            case Tool.Box when released && anchor is { } from:
                Level.FillBox(from, (cx, cy), code);
                anchor = null;
                break;
            case Tool.Fill when pressed:
                Level.Flood(cx, cy, code);
                break;
            case Tool.Pick when pressed:
                PickBrush();
                tool = Tool.Pen;
                break;
        }

        if (a.Pressed("melee", 0) || (!overBar && input.MousePressed(MouseButton.Right)))
        {
            Remember();
        }
        if (a.Held("melee", 0) || (!overBar && input.MouseHeld(MouseButton.Right)))
        {
            Level.Set(cx, cy, Tiles.Empty);
        }
        // the shoot action also has the left mouse button, which paints here, so a left click isn't a pick
        if ((a.Pressed("shoot", 0) && !input.MousePressed(MouseButton.Left)) || input.MousePressed(MouseButton.Middle))
        {
            PickBrush();
        }
        if (a.Pressed("test", 0))
        {
            Test(engine);
        }
    }

    /// <summary>Like an eyedropper: the brush becomes whatever is under the cursor.</summary>
    void PickBrush()
    {
        var found = Array.FindIndex(Tiles.Palette, p => p.Code == Level[cx, cy]);
        brush = found >= 0 ? found : brush;
    }

    /// <summary>Keeps a copy of the level before a change, for undo.</summary>
    void Remember()
    {
        undo.Add(Level.ToData());
        if (undo.Count > MaxUndo)
        {
            undo.RemoveAt(0);
        }
    }

    void Undo()
    {
        if (undo.Count == 0)
        {
            Say("Nothing to undo");
            return;
        }
        Level = new Level(undo[^1]);
        undo.RemoveAt(undo.Count - 1);
        Rescenery();
        Say("Undone");
    }

    void Say(string text)
    {
        message = text;
        messageTime = 2;
    }

    void MoveCursor(int x, int y)
    {
        cx = Math.Clamp(x, 0, Level.MaxCols - 1);
        cy = Math.Clamp(y, 0, Level.Rows - 1);
        if (cx >= Level.Cols - 1)
        {
            Level.Grow(8);
            cx = Math.Min(cx, Level.Cols - 1);
        }
        // scroll to keep a few tiles of room round the cursor
        var px = cx * C;
        camX = Math.Clamp(camX, px + 4 * C - screen.X, px - 3 * C);
        camX = Math.Clamp(camX, 0, MathF.Max(0, Level.Width - screen.X));
    }

    void Save(Engine engine)
    {
        levels[index] = Level.ToData();
        LevelStore.Save(engine, levels);
        engine.Log.Info($"Saved level {index + 1} \"{Level.Name}\" ({levels[index].Rows[0].Length} columns)");
        Say("Saved");
    }

    public void Test(Engine engine)
    {
        Save(engine);
        var at = index;
        SlashGame.Go(engine, "play", () => new PlayScene(levels, at, editing: at));
    }

    public void SaveAndExit(Engine engine)
    {
        Save(engine);
        engine.Scenes.Switch("editmenu");
    }

    void OpenInfo(Engine engine)
    {
        engine.Scenes.Register("levelinfo", () => new LevelInfoScene(this));
        engine.Scenes.Push("levelinfo");
    }

    /// <summary>The toolbar sits at the top, moving to the bottom when the cursor is up there.</summary>
    RectF ToolBar() => new(0, cy <= 2 ? screen.Y - Bar : 0, screen.X, Bar);

    /// <summary>Tools and undo on the left, then every brush, then the Info, Test and Exit buttons.</summary>
    List<BarItem> BarItems()
    {
        var y = ToolBar().Y + 8;
        var items = new List<BarItem>();
        foreach (var t in Enum.GetValues<Tool>())
        {
            var tips = t switch
            {
                Tool.Pen => "Pen tool: paint one tile at a time",
                Tool.Box => "Box tool: drag to fill a rectangle",
                Tool.Fill => "Fill tool: fill a patch of matching tiles",
                _ => "Pick tool: click a tile to make it the brush",
            };
            items.Add(new(new RectF(8 + (int)t * Slot, y, C + 4, C + 4), tips, _ => tool = t, tool == t, (r, at) => Word(r, at, t.ToString())));
        }
        items.Add(new(new RectF(8 + 4 * Slot, y, C + 4, C + 4), "Undo the last change", _ => Undo(), false, (r, at) => Word(r, at, "Undo")));

        var left = 8 + 5 * Slot + 12;
        for (var i = 0; i < Tiles.Palette.Length; i++)
        {
            var slot = i;
            var (code, name) = Tiles.Palette[i];
            items.Add(new(new RectF(left + i * Slot, y, C + 4, C + 4), $"Brush: {name}", _ => brush = slot, brush == i, (r, at) => BrushIcon(r, code, at)));
        }

        var buttons = new (string Text, string Tip, Action<Engine> Click)[]
        {
            ("Info", "Level name, author and scenery", OpenInfo),
            ("Test", "Play this level (saves first)", Test),
            ("Exit", "Save and go back to the level list", SaveAndExit),
        };
        var bx = left + Tiles.Palette.Length * Slot + 12;
        var width = (screen.X - 8 - bx - 2 * 6) / 3;
        for (var i = 0; i < buttons.Length; i++)
        {
            var (text, buttonTip, click) = buttons[i];
            items.Add(new(new RectF(bx + i * (width + 6), y, width, C + 4), buttonTip, click, false, (r, at) => Word(r, at, text, width)));
        }
        return items;
    }

    static void Word(IRenderer r, Vector2 at, string text, float width = C + 4)
    {
        var size = r.MeasureText(text, 14);
        r.DrawText(text, at + new Vector2((width - size.X) / 2, (C + 4 - size.Y) / 2), Color.White, 14);
    }

    void BrushIcon(IRenderer r, char code, Vector2 at)
    {
        var inner = at + new Vector2(2);
        switch (code)
        {
            case Tiles.Door:
                // two tiles tall in the level, so it gets a small icon here
                r.FillRect(new RectF(inner + new Vector2(10, 4), new(20, 36)), Art.DoorColor);
                r.DrawText("D", inner + new Vector2(15, 12), Color.Black, 16);
                break;
            case Tiles.Start or Tiles.Exit:
                // the teleporters, with their beams cut down to fit the slot
                Art.Teleporter(r, inner, time, code == Tiles.Start ? Art.StartColor : Art.ExitColor, C - 14);
                break;
            case Tiles.Empty:
                r.DrawText("X", inner + new Vector2(13, 10), Color.Red, 22);
                break;
            default:
                if (Tiles.IsMonster(code))
                {
                    Art.MonsterIcon(r, sprites[code], code, new RectF(inner, new(C, C)), fit: true);
                }
                else
                {
                    Art.Tile(r, code, inner, time);
                }
                break;
        }
    }

    /// <summary>A tile in the level grid; monsters show their sprite standing in the tile.</summary>
    void Paint(IRenderer r, char tile, Vector2 at)
    {
        if (Tiles.IsMonster(tile))
        {
            Art.MonsterIcon(r, sprites[tile], tile, new RectF(at, new(C, C)));
            return;
        }
        Art.Tile(r, tile, at, time);
    }

    void Draw(World w, IRenderer r)
    {
        scenery.Draw(r, camX, screen);
        var cam = new Vector2(camX, 0);
        var first = (int)MathF.Floor(camX / C);
        var cols = Enumerable.Range(first, (int)(screen.X / C) + 2).Where(x => x < Level.Cols).ToList();
        foreach (var x in cols)
        {
            r.FillRect(new RectF(x * C - camX, 0, 1, screen.Y), new Color(255, 255, 255, 30));
        }
        for (var y = 0; y < Level.Rows; y++)
        {
            r.FillRect(new RectF(0, y * C, screen.X, 1), new Color(255, 255, 255, 30));
        }
        var end = Level.Width - camX;
        if (end < screen.X)
        {
            r.FillRect(new RectF(end, 0, screen.X - end, screen.Y), new Color(0, 0, 0, 150));
        }
        foreach (var behind in new[] { true, false })
        {
            foreach (var x in cols)
            {
                for (var y = 0; y < Level.Rows; y++)
                {
                    var tile = Level[x, y];
                    if ((tile is Tiles.Door or Tiles.Exit or Tiles.Start) == behind)
                    {
                        Paint(r, tile, Level.CellPos(x, y) - cam);
                    }
                }
            }
        }

        if (anchor is { } from)
        {
            // the box being dragged out
            var (x0, y0) = (Math.Min(from.X, cx), Math.Min(from.Y, cy));
            var size = new Vector2(Math.Abs(from.X - cx) + 1, Math.Abs(from.Y - cy) + 1) * C;
            r.FillRect(new RectF(Level.CellPos(x0, y0) - cam, size), new Color(255, 215, 80, 60));
            r.StrokeRect(new RectF(Level.CellPos(x0, y0) - cam, size), Color.Gold);
        }

        // the cursor, with a blinking preview of the brush
        var at = Level.CellPos(cx, cy) - cam;
        if ((int)(time * 4) % 2 == 0 && Tiles.Palette[brush].Code != Tiles.Empty)
        {
            Paint(r, Tiles.Palette[brush].Code, at);
        }
        r.StrokeRect(new RectF(at - new Vector2(2), new(C + 4, C + 4)), Color.Gold);
        r.StrokeRect(new RectF(at, new(C, C)), Color.Black);

        DrawToolBar(r);
    }

    void DrawToolBar(IRenderer r)
    {
        var bar = ToolBar();
        r.FillRect(bar, new Color(10, 16, 24, 225));
        foreach (var item in BarItems())
        {
            var hot = tip == item.Tip;
            r.FillRect(item.Rect, item.Selected ? Color.Gold : hot ? new Color(70, 80, 100) : new Color(32, 40, 54));
            if (item.Selected)
            {
                r.FillRect(new RectF(item.Rect.X + 2, item.Rect.Y + 2, item.Rect.W - 4, item.Rect.H - 4), new Color(32, 40, 54));
            }
            item.Icon(r, item.Rect.Position);
        }

        // the status strip on the other edge: what's selected, or what the mouse points at, plus the keys
        var strip = new RectF(0, bar.Y > 0 ? 0 : screen.Y - 26, screen.X, 26);
        r.FillRect(strip, new Color(10, 16, 24, 210));
        var cells = Level.Cells().Select(c => c.C).ToHashSet();
        var warning = !cells.Contains(Tiles.Start) ? "   No start tile yet!" : !cells.Contains(Tiles.Exit) ? "   No exit tile yet!" : "";
        var status = messageTime > 0
            ? message
            : tip ?? $"{tool}  -  {Tiles.Palette[brush].Name}  -  x {cx + 1}/{Level.Cols}  y {cy + 1}{warning}";
        r.DrawText(status, new(10, strip.Y + 4), messageTime > 0 ? Art.ExitColor : warning.Length > 0 && tip is null ? Color.Hex("#ff9090") : Color.White, 15);
        var keys = "Space paint  K erase  J pick  Q/E brush  T tool  U undo  F5 test  Esc info";
        r.DrawText(keys, new(screen.X - r.MeasureText(keys, 14).X - 10, strip.Y + 5), Color.Gray, 14);
    }
}

/// <summary>
/// A panel over the editor for the level's details: its name (which also seeds the background), its author and its
/// scenery theme, plus testing and leaving. Back closes it.
/// </summary>
sealed class LevelInfoScene(EditorScene editor) : Scene
{
    string theme = "Auto";

    public override void Enter(Engine engine)
    {
        var center = engine.ScreenSize.X / 2;
        var level = editor.Level;
        var panel = new RectF(center - 330, 110, 660, 500);
        Draws.Insert(0, (w, r) =>
        {
            r.FillRect(new RectF(Vector2.Zero, engine.ScreenSize), new Color(0, 0, 0, 130));
            r.FillRect(panel, new Color(16, 24, 32, 240));
            r.StrokeRect(panel, Color.Gold);
        });
        Menu.Centered(this, engine, "Level info", 130, Color.Gold, 40);

        void Row(string label, float y, object control)
        {
            World.Create(new Transform(new(center - 300, y + 12)), new Label(label, Color.Gray, 20));
            World.Create(new Transform(new(center - 160, y)), control);
        }

        Row("Name", 200, new TextInput(level.Name, new(440, 48), "Level name", 32));
        Row("Author", 262, new TextInput(level.Author, new(440, 48), "Who made it", 32));
        var themes = Scenery.ThemeNames;
        theme = themes.Contains(level.Theme) ? level.Theme : "Auto";
        Row("Scenery", 324, new Dropdown(themes, new(440, 48), Array.IndexOf(themes, theme), (_, i) =>
        {
            theme = themes[i];
            Apply(); // so the background behind the panel changes straight away
        }));
        World.Create(new Transform(new(center - 160, 380)), new Label("Auto picks scenery from the name. The name also shapes the hills.", Color.Gray, 14));

        var back = World.Create(new Transform(new(center - 300, 430)), new Button("Back to editing", new(290, 50), e => Close(e)));
        World.Create(new Transform(new(center + 10, 430)), new Button("Test level", new(290, 50), e =>
        {
            Apply();
            editor.Test(e);
        }));
        World.Create(new Transform(new(center - 300, 492)), new Button("Save and exit", new(290, 50), e =>
        {
            Apply();
            editor.SaveAndExit(e);
        }));
        World.Res<UiState>().Focused = back;

        Updates.Add((w, f) =>
        {
            if (!w.Res<UiState>().ListOpen && f.Engine.Actions.PressedByAnyone("back"))
            {
                Close(f.Engine);
            }
        });
    }

    void Apply()
    {
        var boxes = World.Query<TextInput, Transform>().OrderBy(x => x.B.Position.Y).Select(x => x.A.Value).ToList();
        editor.SetInfo(boxes[0], boxes[1], theme);
    }

    void Close(Engine engine)
    {
        Apply();
        engine.Scenes.Pop();
    }
}
