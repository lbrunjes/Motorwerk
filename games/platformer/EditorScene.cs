using System.Numerics;
using Motorwerk;

namespace Platformer;

/// <summary>
/// The level editor, pushed over the game. Mouse: left drag paints, right drag erases, shift + drag fills a
/// rectangle, alt + click picks a tile, middle drag (or space + drag) pans, the wheel zooms. Keyboard and pads
/// move a tile cursor and paint with it, so a level can be built without a mouse. The menu (Esc / Start) names,
/// resizes, saves, loads, deletes and plays levels.
/// </summary>
public sealed class EditorScene(LevelStore store, Level? start, Action<Level> play) : Scene
{
    const int S = Level.TileSize;
    const float RowH = 35;
    static readonly RectF Header = new(0, 0, 1280, 40);
    static readonly RectF Palette = new(0, 40, 200, 656);
    static readonly RectF Footer = new(0, 696, 1280, 24);
    static readonly RectF Canvas = new(200, 40, 1080, 656);
    static readonly Color Panel = Color.Hex("#262a31");
    static readonly Color Line = Color.Hex("#111111");

    /// <summary>A drag in progress: painting a line of tiles, a rectangle, or panning.</summary>
    sealed class Drag
    {
        public required string Kind { get; init; }   // "paint", "rect" or "pan"
        public bool FromCursor { get; init; }        // started with the keyboard or a pad, not the mouse
        public Tile Value { get; init; }
        public required Level Before { get; init; }
        public bool Changed { get; set; }
        public (int X, int Y) Last { get; set; }
        public (int X, int Y) Corner { get; init; }
        public Vector2 LastMouse { get; set; }
    }

    Engine engine = null!;
    Level level = null!;
    Tile selected = Tile.Solid;
    View view;
    readonly List<Level> undo = [], redo = [];
    Drag? drag;
    (int X, int Y) cursor;
    bool cursorShown, grid = true, preview, help;
    string message = "";
    float messageTime;
    readonly Dictionary<string, float> repeat = [];

    public bool Dirty { get; private set; }
    public Level Current => level;
    public LevelStore Store => store;

    public override void Enter(Engine engine)
    {
        this.engine = engine;
        Background = Color.Hex("#15171b");
        if (start is null)
        {
            NewLevel(48, 20);
        }
        else
        {
            SetLevel(start.Copy(), dirty: false);
        }
        Updates.Add(Update);
        Draws.Add(Draw);
    }

    // ---------------- level changes (also used by the menu) ----------------

    void SetLevel(Level l, bool dirty)
    {
        level = l;
        undo.Clear();
        redo.Clear();
        Dirty = dirty;
        cursor = (Math.Min(2, l.Width - 1), Math.Max(0, l.Height - 3));
        Fit();
    }

    public void NewLevel(int width, int height)
    {
        var names = store.List().Select(l => l.Name.ToLowerInvariant()).ToHashSet();
        var i = 1;
        while (names.Contains($"level{i}"))
        {
            i++;
        }
        SetLevel(Level.Blank(Math.Clamp(width, 4, Level.MaxSize), Math.Clamp(height, 4, Level.MaxSize), $"level{i}"), dirty: true);
    }

    public bool Load(int id)
    {
        if (store.Load(id) is not { } l)
        {
            Say("Couldn't load that level.");
            return false;
        }
        SetLevel(l, dirty: false);
        Say($"Loaded \"{l.Name}\"");
        return true;
    }

    public void Rename(string name)
    {
        name = name.Trim();
        if (name != "" && name != level.Name)
        {
            level = level with { Name = name };
            Dirty = true;
        }
    }

    /// <summary>Resizes, keeping the bottom-left corner where it is (undoable).</summary>
    public void Resize(int width, int height)
    {
        width = Math.Clamp(width, 4, Level.MaxSize);
        height = Math.Clamp(height, 4, Level.MaxSize);
        if (width == level.Width && height == level.Height)
        {
            return;
        }
        PushUndo(level.Copy());
        level = level.Resize(width, height);
        Dirty = true;
        Fit();
    }

    /// <summary>Saves the open level (or a copy as a new one). False, with the reason shown, if it couldn't.</summary>
    public bool Save(bool asNew = false)
    {
        var (saved, error) = store.Save(asNew ? level with { Id = null } : level);
        if (saved is null)
        {
            Say($"Couldn't save: {error}");
            return false;
        }
        level = level with
        {
            Id = saved.Id,
            Name = saved.Name,
        };
        Dirty = false;
        Say($"Saved \"{saved.Name}\"");
        return true;
    }

    /// <summary>Deletes a level from the store. The open one stays open, as a new unsaved level.</summary>
    public void Delete(int id)
    {
        var name = store.List().FirstOrDefault(l => l.Id == id)?.Name ?? "level";
        store.Delete(id);
        if (level.Id == id)
        {
            level = level with { Id = null };
            Dirty = true;
        }
        Say($"Deleted \"{name}\"");
    }

    /// <summary>Saves, leaves the editor and plays the level.</summary>
    public void SaveAndPlay()
    {
        if (!Save())
        {
            return;
        }
        Leave();
        play(level.Copy());
    }

    /// <summary>Back to the game: closes the editor and anything open over it (its menu, a question).</summary>
    public void Leave() => Close(andEditor: true);

    /// <summary>Back to the editor: closes anything open over it.</summary>
    public void CloseOver() => Close(andEditor: false);

    void Close(bool andEditor)
    {
        var over = engine.Scenes.Stack.Count - engine.Scenes.Stack.TakeWhile(scene => scene != this).Count() - 1;
        for (var i = 0; i < over + (andEditor ? 1 : 0); i++)
        {
            engine.Scenes.Pop();
        }
    }

    public void ShowHelp() => help = true;

    public void Say(string text)
    {
        message = text;
        messageTime = 4;
    }

    void PushUndo(Level snapshot)
    {
        undo.Add(snapshot);
        if (undo.Count > 200)
        {
            undo.RemoveAt(0);
        }
        redo.Clear();
    }

    public void Undo() => Restore(undo, redo);

    public void Redo() => Restore(redo, undo);

    /// <summary>Undo and redo change tiles and size, not the level's name or id.</summary>
    void Restore(List<Level> from, List<Level> to)
    {
        if (from.Count == 0)
        {
            return;
        }
        to.Add(level.Copy());
        level = from[^1] with
        {
            Name = level.Name,
            Id = level.Id,
        };
        from.RemoveAt(from.Count - 1);
        Dirty = true;
    }

    public void Fit()
    {
        float lw = level.Width * S, lh = level.Height * S;
        var zoom = Math.Clamp(MathF.Min(Canvas.W / (lw + S * 2), Canvas.H / (lh + S * 2)), 0.1f, 3);
        view = new View(new(lw / 2, lh / 2), zoom, Canvas);
    }

    void ZoomAt(Vector2 screen, float factor)
    {
        var world = view.ToWorld(screen);
        var zoom = Math.Clamp(view.Zoom * factor, 0.1f, 4);
        view = view with
        {
            Zoom = zoom,
            Center = world - (screen - Canvas.Center) / zoom,
        };
    }

    bool PaintLine((int X, int Y) from, (int X, int Y) to, Tile value)
    {
        // Bresenham, so quick drags don't leave gaps.
        var (x, y) = from;
        int dx = Math.Abs(to.X - x), dy = -Math.Abs(to.Y - y);
        int sx = x < to.X ? 1 : -1, sy = y < to.Y ? 1 : -1;
        var err = dx + dy;
        var changed = false;
        while (true)
        {
            changed |= level.Set(x, y, value);
            if (x == to.X && y == to.Y)
            {
                return changed;
            }
            var e2 = 2 * err;
            if (e2 >= dy)
            {
                err += dy;
                x += sx;
            }
            if (e2 <= dx)
            {
                err += dx;
                y += sy;
            }
        }
    }

    static ((int X, int Y) Min, (int X, int Y) Max) Bounds((int X, int Y) a, (int X, int Y) b) =>
        ((Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), (Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));

    /// <summary>Ends a drag: fills a rectangle, and keeps an undo step if anything changed.</summary>
    void Finish((int X, int Y) at)
    {
        if (drag is null)
        {
            return;
        }
        if (drag.Kind == "rect")
        {
            var (min, max) = Bounds(drag.Corner, at);
            for (var y = min.Y; y <= max.Y; y++)
            {
                for (var x = min.X; x <= max.X; x++)
                {
                    drag.Changed |= level.Set(x, y, drag.Value);
                }
            }
        }
        if (drag.Changed)
        {
            PushUndo(drag.Before);
            Dirty = true;
        }
        drag = null;
    }

    // ---------------- input ----------------

    (int X, int Y) TileAt(Vector2 screen)
    {
        var w = view.ToWorld(screen);
        return ((int)MathF.Floor(w.X / S), (int)MathF.Floor(w.Y / S));
    }

    /// <summary>Header buttons: label, where, and what they do.</summary>
    IEnumerable<(string Label, RectF Rect, Action Act)> HeaderButtons()
    {
        var x = 8f;
        foreach (var (label, act) in new (string, Action)[]
        {
            ("Menu", OpenMenu),
            ("Undo", Undo),
            ("Redo", Redo),
            ("Fit", Fit),
            (grid ? "Grid: on" : "Grid: off", () => grid = !grid),
            (preview ? "Lever: ON" : "Lever: OFF", () => preview = !preview),
            ("Help", () => help = !help),
            ("Save", () => Save()),
            ("Save & Play ▶", SaveAndPlay),
        })
        {
            var w = engine.Renderer.MeasureText(label, 15).X + 20;
            yield return (label, new RectF(x, 7, w, 26), act);
            x += w + 6;
        }
    }

    void OpenMenu()
    {
        Finish(cursor);
        engine.Scenes.Register("editor-menu", () => new EditorMenuScene(this));
        engine.Scenes.Push("editor-menu");
    }

    void Update(World w, Frame f)
    {
        messageTime -= f.Dt;
        var a = engine.Actions;
        var input = f.Input;
        var ctrl = input.Held(Key.LeftCtrl) || input.Held(Key.RightCtrl);
        var shift = input.Held(Key.LeftShift) || input.Held(Key.RightShift);

        if (a.PressedByAnyone("ed_menu"))
        {
            if (drag is { Kind: "rect", FromCursor: true })
            {
                drag = null;   // Esc cancels a rectangle being marked out
                return;
            }
            OpenMenu();
            return;
        }
        if (ctrl)
        {
            if (input.Pressed(Key.S))
            {
                Save();
            }
            if (input.Pressed(Key.Z) && !shift)
            {
                Undo();
            }
            if (input.Pressed(Key.Y) || input.Pressed(Key.Z) && shift)
            {
                Redo();
            }
        }
        else
        {
            Shortcuts(f);
        }
        Mouse(f, shift);
        Cursor(f);
    }

    /// <summary>Keys and pad buttons that aren't about the cursor: tiles, zoom, pan, fit, grid, help, undo.</summary>
    void Shortcuts(Frame f)
    {
        var a = engine.Actions;
        for (var i = 0; i < Level.Defs.Length; i++)
        {
            if (a.Pressed($"tile_{i}"))
            {
                selected = Level.Defs[i].Id;
            }
        }
        var step = (a.PressedByAnyone("ed_next_tile") ? 1 : 0) - (a.PressedByAnyone("ed_prev_tile") ? 1 : 0);
        if (step != 0)
        {
            selected = Level.Defs[(Array.FindIndex(Level.Defs, d => d.Id == selected) + step + Level.Defs.Length) % Level.Defs.Length].Id;
        }
        if (a.PressedByAnyone("ed_fit"))
        {
            Fit();
        }
        if (a.Pressed("ed_grid"))
        {
            grid = !grid;
        }
        if (a.Pressed("ed_preview"))
        {
            preview = !preview;
        }
        if (a.Pressed("ed_help"))
        {
            help = !help;
        }
        if (a.PressedByAnyone("ed_undo"))
        {
            Undo();
        }
        var anchor = cursorShown ? view.ToScreen(new((cursor.X + 0.5f) * S, (cursor.Y + 0.5f) * S)) : Canvas.Center;
        var zoom = Enumerable.Range(0, InputState.MaxPads).Sum(p => a.Value("ed_zoom_in", p) - a.Value("ed_zoom_out", p));
        if (zoom != 0)
        {
            ZoomAt(anchor, MathF.Pow(2.5f, zoom * f.Dt));
        }
        var pan = Enumerable.Range(0, InputState.MaxPads).Aggregate(Vector2.Zero, (sum, p) => sum + a.Direction(p, "ed_pan_left", "ed_pan_right", "ed_pan_up", "ed_pan_down"));
        if (pan != Vector2.Zero)
        {
            view = view with { Center = view.Center + pan * 700 * f.Dt / view.Zoom };
        }
    }

    void Mouse(Frame f, bool shift)
    {
        var input = f.Input;
        var mouse = input.MousePosition;
        var tile = TileAt(mouse);
        var overCanvas = Canvas.Contains(mouse) && !help;
        if (input.MousePosition != input.PreviousMousePosition)
        {
            cursorShown = false;
        }
        if (input.MouseWheel != 0 && overCanvas)
        {
            ZoomAt(mouse, MathF.Exp(input.MouseWheel * 0.15f));
        }
        var left = input.MousePressed(MouseButton.Left);
        var right = input.MousePressed(MouseButton.Right);
        var middle = input.MousePressed(MouseButton.Middle);
        if (left && Header.Contains(mouse))
        {
            HeaderButtons().FirstOrDefault(b => b.Rect.Contains(mouse)).Act?.Invoke();
            return;
        }
        if (left && Palette.Contains(mouse))
        {
            var row = (int)((mouse.Y - Palette.Y - 24) / RowH);
            if (row >= 0 && row < Level.Defs.Length)
            {
                selected = Level.Defs[row].Id;
            }
            return;
        }
        if (help && (left || right))
        {
            help = false;
            return;
        }
        if (overCanvas && drag is null && (left || right || middle))
        {
            if (middle || left && input.Held(Key.Space))
            {
                drag = new Drag
                {
                    Kind = "pan",
                    Before = level,
                    LastMouse = mouse,
                };
            }
            else if (left && (input.Held(Key.LeftAlt) || input.Held(Key.RightAlt)))
            {
                Pick(tile);
            }
            else
            {
                var value = right ? Tile.Empty : selected;
                drag = new Drag
                {
                    Kind = shift ? "rect" : "paint",
                    Value = value,
                    Before = level.Copy(),
                    Corner = tile,
                    Last = tile,
                    Changed = !shift && level.Set(tile.X, tile.Y, value),
                };
            }
        }
        if (drag is null || drag.FromCursor)
        {
            return;
        }
        var held = input.MouseHeld(MouseButton.Left) || input.MouseHeld(MouseButton.Right) || input.MouseHeld(MouseButton.Middle);
        switch (drag.Kind)
        {
            case "pan":
                view = view with { Center = view.Center - (mouse - drag.LastMouse) / view.Zoom };
                drag.LastMouse = mouse;
                break;
            case "paint":
                drag.Changed |= PaintLine(drag.Last, tile, drag.Value);
                drag.Last = tile;
                break;
        }
        if (!held)
        {
            Finish(tile);
        }
    }

    void Pick((int X, int Y) tile)
    {
        if (level.InBounds(tile.X, tile.Y))
        {
            selected = level[tile.X, tile.Y];
        }
    }

    /// <summary>True on the first frame a direction is held, then again every so often while it stays held.</summary>
    bool Repeat(string action, float dt)
    {
        var held = Enumerable.Range(0, InputState.MaxPads).Any(p => engine.Actions.Held(action, p));
        if (!held)
        {
            repeat.Remove(action);
            return false;
        }
        var t = repeat.GetValueOrDefault(action, -1);
        var fire = t < 0 || t > 0.3f;
        repeat[action] = fire && t >= 0 ? 0.24f : (t < 0 ? 0 : t) + dt;
        return fire;
    }

    /// <summary>The keyboard and pad cursor: move, paint (hold and move for a line), erase, rectangles, pick.</summary>
    void Cursor(Frame f)
    {
        var a = engine.Actions;
        var move = (X: (Repeat("ed_right", f.Dt) ? 1 : 0) - (Repeat("ed_left", f.Dt) ? 1 : 0), Y: (Repeat("ed_down", f.Dt) ? 1 : 0) - (Repeat("ed_up", f.Dt) ? 1 : 0));
        if (move != (0, 0))
        {
            cursorShown = true;
            cursor = (Math.Clamp(cursor.X + move.X, 0, level.Width - 1), Math.Clamp(cursor.Y + move.Y, 0, level.Height - 1));
            KeepCursorInView();
        }
        if (drag is { FromCursor: true, Kind: "paint" })
        {
            drag.Changed |= PaintLine(drag.Last, cursor, drag.Value);
            drag.Last = cursor;
            var button = drag.Value == Tile.Empty ? "ed_erase" : "ed_paint";
            if (!Enumerable.Range(0, InputState.MaxPads).Any(p => a.Held(button, p)))
            {
                Finish(cursor);
            }
            return;
        }
        var paint = a.PressedByAnyone("ed_paint");
        var erase = a.PressedByAnyone("ed_erase");
        if ((paint || erase) && drag is null)
        {
            cursorShown = true;
            var value = erase ? Tile.Empty : selected;
            drag = new Drag
            {
                Kind = "paint",
                FromCursor = true,
                Value = value,
                Before = level.Copy(),
                Last = cursor,
                Changed = level.Set(cursor.X, cursor.Y, value),
            };
        }
        if (a.PressedByAnyone("ed_rect"))
        {
            cursorShown = true;
            if (drag is { Kind: "rect", FromCursor: true })
            {
                Finish(cursor);
            }
            else if (drag is null)
            {
                drag = new Drag
                {
                    Kind = "rect",
                    FromCursor = true,
                    Value = selected,
                    Before = level.Copy(),
                    Corner = cursor,
                };
            }
        }
        if (a.PressedByAnyone("ui_cancel") && drag is { Kind: "rect", FromCursor: true })
        {
            drag = null;
        }
        if (a.PressedByAnyone("ed_pick"))
        {
            Pick(cursorShown ? cursor : TileAt(f.Input.MousePosition));
        }
    }

    void KeepCursorInView()
    {
        var visible = view.Visible;
        var margin = S * 1.5f;
        var c = new Vector2((cursor.X + 0.5f) * S, (cursor.Y + 0.5f) * S);
        var shift = new Vector2(
            c.X < visible.X + margin ? c.X - (visible.X + margin) : c.X > visible.X + visible.W - margin ? c.X - (visible.X + visible.W - margin) : 0,
            c.Y < visible.Y + margin ? c.Y - (visible.Y + margin) : c.Y > visible.Y + visible.H - margin ? c.Y - (visible.Y + visible.H - margin) : 0);
        view = view with { Center = view.Center + shift };
    }

    // ---------------- drawing ----------------

    void Draw(World w, IRenderer r)
    {
        r.FillRect(Canvas, Color.Hex("#15171b"));
        var pen = Pen.World(r, view);
        var lw = level.Width * S;
        var lh = level.Height * S;
        var a = view.ToScreen(Vector2.Zero);
        var b = view.ToScreen(new(lw, lh));
        var shown = new RectF(MathF.Max(a.X, Canvas.X), MathF.Max(a.Y, Canvas.Y), MathF.Min(b.X, Canvas.X + Canvas.W) - MathF.Max(a.X, Canvas.X), MathF.Min(b.Y, Canvas.Y + Canvas.H) - MathF.Max(a.Y, Canvas.Y));
        if (shown.W > 0 && shown.H > 0)
        {
            Art.Sky(r, shown);
        }
        Art.Tiles(pen, level, view.Visible, new TileLook(preview, Editor: true, (float)engine.Time));
        DrawGrid(pen, lw, lh);
        r.StrokeRect(new RectF(a, b - a), Color.Hex("#7fb3ff"));
        r.StrokeRect(new RectF(a - Vector2.One, b - a + new Vector2(2, 2)), Color.Hex("#7fb3ff"));

        // Spawn numbers: the game hands spawns out left to right.
        var spawns = level.Spawns();
        foreach (var ((x, y), i) in spawns.Take(Level.MaxPlayers).Select((s, i) => (s, i)))
        {
            pen.Text($"P{i + 1}", new((x + 0.5f) * S, y * S - 7), 10, Art.SlotColor(i));
        }
        DrawMarks(pen, r);
        DrawPanels(w, r, spawns.Count);
        if (help)
        {
            DrawHelp(w, r);
        }
    }

    void DrawGrid(Pen pen, float lw, float lh)
    {
        if (!grid || view.Zoom <= 0.3f)
        {
            return;
        }
        var v = view.Visible;
        var thin = 1 / view.Zoom;
        var color = new Color(255, 255, 255, 20);
        for (var x = Math.Max(0, (int)(v.X / S)); x <= Math.Min(level.Width, (int)((v.X + v.W) / S) + 1); x++)
        {
            pen.Fill(x * S, 0, thin, lh, color);
        }
        for (var y = Math.Max(0, (int)(v.Y / S)); y <= Math.Min(level.Height, (int)((v.Y + v.H) / S) + 1); y++)
        {
            pen.Fill(0, y * S, lw, thin, color);
        }
    }

    /// <summary>The rectangle being marked out, the tile under the mouse, and the keyboard/pad cursor.</summary>
    void DrawMarks(Pen pen, IRenderer r)
    {
        var mouseTile = TileAt(engine.Input.MousePosition);
        var at = drag?.FromCursor == true || cursorShown ? cursor : mouseTile;
        if (drag?.Kind == "rect")
        {
            var (min, max) = Bounds(drag.Corner, at);
            var (x, y, w, h) = (min.X * S, min.Y * S, (max.X - min.X + 1) * S, (max.Y - min.Y + 1) * S);
            pen.Fill(x, y, w, h, drag.Value == Tile.Empty ? new Color(231, 76, 60, 64) : new Color(127, 179, 255, 64));
            pen.Stroke(x, y, w, h, Color.White);
        }
        else if (!cursorShown && Canvas.Contains(engine.Input.MousePosition) && level.InBounds(mouseTile.X, mouseTile.Y))
        {
            if (selected != Tile.Empty)
            {
                Art.Draw(pen with { Fade = 0.5f, FadeTo = Art.SkyMid }, selected, mouseTile.X, mouseTile.Y, Tile.Empty, new TileLook(true, true, 0));
            }
            pen.Stroke(mouseTile.X * S, mouseTile.Y * S, S, S, Color.White);
        }
        if (cursorShown)
        {
            var yellow = Color.Hex("#ffd24a");
            pen.Fill(cursor.X * S - 2, cursor.Y * S - 2, S + 4, 3, yellow);
            pen.Fill(cursor.X * S - 2, cursor.Y * S + S - 1, S + 4, 3, yellow);
            pen.Fill(cursor.X * S - 2, cursor.Y * S - 2, 3, S + 4, yellow);
            pen.Fill(cursor.X * S + S - 1, cursor.Y * S - 2, 3, S + 4, yellow);
        }
    }

    void DrawPanels(World w, IRenderer r, int spawnCount)
    {
        // Panels go over the canvas edges (tiles aren't clipped).
        r.FillRect(Header, Panel);
        r.FillRect(new RectF(0, Header.H - 1, 1280, 1), Line);
        foreach (var (label, rect, _) in HeaderButtons())
        {
            var hover = rect.Contains(engine.Input.MousePosition);
            var primary = label.StartsWith("Save &");
            r.FillRect(rect, primary ? Color.Hex(hover ? "#379a3c" : "#2e7d32") : Color.Hex(hover ? "#3b414c" : "#31363f"));
            r.StrokeRect(rect, Color.Hex(primary ? "#3c9a41" : "#454b56"));
            r.DrawText(label, new(rect.X + 10, rect.Y + 5), Color.Hex("#e6e6e6"), 15);
        }
        var title = $"{level.Name}{(level.Id is null ? "  (not saved yet)" : "")}";
        r.DrawText(title, new(1280 - 12 - r.MeasureText(title, 16).X, 11), Color.Hex("#aab0bb"), 16);

        r.FillRect(Palette, Color.Hex("#22252b"));
        r.FillRect(new RectF(Palette.W - 1, Palette.Y, 1, Palette.H), Line);
        r.DrawText("TILES", new(10, Palette.Y + 6), Color.Hex("#8b93a1"), 12);
        for (var i = 0; i < Level.Defs.Length; i++)
        {
            var def = Level.Defs[i];
            var row = new RectF(6, Palette.Y + 24 + i * RowH, 188, RowH - 2);
            if (def.Id == selected)
            {
                r.FillRect(row, Color.Hex("#2c3442"));
                r.StrokeRect(row, Color.Hex("#7fb3ff"));
            }
            var icon = new RectF(row.X + 4, row.Y + 2, 28, 28);
            r.FillRect(icon, Color.Hex("#2f4a72"));
            var tilePen = Pen.World(r, new View(new(S / 2f, S / 2f), icon.W / S, icon));
            if (def.Id == Tile.Empty)
            {
                tilePen.Line(new(8, 8), new(24, 24), 3, Color.Hex("#e74c3c"));
                tilePen.Line(new(24, 8), new(8, 24), 3, Color.Hex("#e74c3c"));
            }
            else
            {
                Art.Draw(tilePen, def.Id, 0, 0, Tile.Empty, new TileLook(def.Id == Tile.BlockA, Editor: true, (float)engine.Time));
            }
            var name = def.Name.Length > 19 ? def.Name[..18] + "…" : def.Name;
            r.DrawText(name, new(row.X + 38, row.Y + 9), Color.Hex("#e6e6e6"), 12);
            r.DrawText(def.Key, new(row.X + row.W - 14, row.Y + 9), Color.Hex("#8b93a1"), 12);
        }
        Icons.DrawText(w, r, "{ed_prev_tile}{ed_next_tile} tile", new(10, Palette.Y + Palette.H - 24), Color.Hex("#8b93a1"), 12);

        r.FillRect(Footer, Panel);
        r.FillRect(new RectF(0, Footer.Y, 1280, 1), Line);
        var at = cursorShown ? cursor : TileAt(engine.Input.MousePosition);
        var parts = new List<string>
        {
            level.InBounds(at.X, at.Y) ? $"x {at.X}, y {at.Y}  ·  {Level.Defs[(int)level[at.X, at.Y]].Name}" : "–",
            $"{MathF.Round(view.Zoom * 100)}%  ·  {level.Width}×{level.Height}  ·  {spawnCount} spawn{(spawnCount == 1 ? "" : "s")}",
        };
        if (messageTime > 0)
        {
            parts.Add(message);
        }
        r.DrawText(string.Join("      ", parts), new(10, Footer.Y + 5), Color.Hex("#aaaabb"), 13);
        if (Dirty)
        {
            const string unsaved = "● unsaved changes";
            r.DrawText(unsaved, new(1280 - 12 - r.MeasureText(unsaved, 13).X, Footer.Y + 5), Color.Hex("#f0b04a"), 13);
        }
        if (drag is { Kind: "rect", FromCursor: true })
        {
            Icons.DrawText(w, r, "Move to the other corner, then {ed_rect} again to fill  ·  {ed_menu} cancels", new(Canvas.X + 12, Canvas.Y + 10), Color.White, 15);
        }
    }

    void DrawHelp(World w, IRenderer r)
    {
        var lines = new[]
        {
            "MOUSE",
            "Left drag: paint     Right drag: erase     Shift + drag: fill a rectangle",
            "Alt + click: pick the tile under the mouse     Middle drag or Space + drag: pan     Wheel: zoom",
            "",
            "KEYBOARD",
            "{ed_up}{ed_down}{ed_left}{ed_right} move the cursor   {ed_paint} paint (hold and move for a line)   {ed_erase} erase   {ed_rect} rectangle   {ed_pick} pick",
            "0-9, E, ], [, C, M, X, L select a tile   {ed_prev_tile}{ed_next_tile} previous / next tile   {ed_zoom_out}{ed_zoom_in} zoom   {ed_fit} fit",
            "{ed_grid} grid   {ed_preview} preview lever ON   Ctrl+Z / Ctrl+Y undo / redo   Ctrl+S save   {ed_menu} menu   {ed_help} this help",
            "",
            "CONTROLLER",
            "{Pad.LStick} move the cursor   {Pad.South} paint   {Pad.West} erase   {Pad.North} rectangle   {Pad.LeftStick} pick",
            "{Pad.LeftShoulder}{Pad.RightShoulder} change tile   {Pad.LeftTrigger+}{Pad.RightTrigger+} zoom   {Pad.RStick} pan   {Pad.RightStick} fit   {Pad.Back} undo   {Pad.Start} menu",
        };
        var box = new RectF(Canvas.X + 30, Canvas.Y + 60, Canvas.W - 60, lines.Length * 30 + 40);
        r.FillRect(box, new Color(10, 12, 18, 235));
        r.StrokeRect(box, Color.Hex("#3a4560"));
        for (var i = 0; i < lines.Length; i++)
        {
            var heading = lines[i] == lines[i].ToUpperInvariant() && lines[i] != "";
            Icons.DrawText(w, r, lines[i], new(box.X + 20, box.Y + 20 + i * 30), heading ? Color.Hex("#8b93a1") : Color.Hex("#e6e6e6"), heading ? 13 : 16);
        }
    }

    /// <summary>The editor's actions, bound once at start.</summary>
    public static void Bind(Engine engine)
    {
        var a = engine.Actions;
        a.Bind("ed_left", "Left", "Pad.DPadLeft", "Pad.LeftX-");
        a.Bind("ed_right", "Right", "Pad.DPadRight", "Pad.LeftX+");
        a.Bind("ed_up", "Up", "Pad.DPadUp", "Pad.LeftY-");
        a.Bind("ed_down", "Down", "Pad.DPadDown", "Pad.LeftY+");
        a.Bind("ed_paint", "Return", "Pad.South");
        a.Bind("ed_erase", "Delete", "Pad.West");
        a.Bind("ed_rect", "R", "Pad.North");
        a.Bind("ed_pick", "P", "Pad.LeftStick");
        a.Bind("ed_prev_tile", "PageUp", "Pad.LeftShoulder");
        a.Bind("ed_next_tile", "PageDown", "Pad.RightShoulder");
        a.Bind("ed_zoom_in", "Equals", "Pad.RightTrigger+");
        a.Bind("ed_zoom_out", "Minus", "Pad.LeftTrigger+");
        a.Bind("ed_pan_left", "Pad.RightX-");
        a.Bind("ed_pan_right", "Pad.RightX+");
        a.Bind("ed_pan_up", "Pad.RightY-");
        a.Bind("ed_pan_down", "Pad.RightY+");
        a.Bind("ed_fit", "F", "Pad.RightStick");
        a.Bind("ed_grid", "G");
        a.Bind("ed_preview", "V");
        a.Bind("ed_help", "H", "F1");
        a.Bind("ed_undo", "Pad.Back");
        a.Bind("ed_menu", "Escape", "Pad.Start");
        string[] keys = ["Num0", "Num1", "Num2", "Num3", "Num4", "Num5", "Num6", "Num7", "Num8", "Num9", "E", "RightBracket", "LeftBracket", "C", "M", "X", "L"];
        for (var i = 0; i < keys.Length; i++)
        {
            a.Bind($"tile_{i}", keys[i]);
        }
    }
}
