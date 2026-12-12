using System.Numerics;
using Motorwerk;

namespace Platformer;

/// <summary>
/// The editor's menu, over the editor: the level's name and size, saving, loading and deleting levels, and
/// playing. Everything works with the mouse, the keyboard or a pad. Cancel (Esc / Start) closes it.
/// </summary>
public sealed class EditorMenuScene(EditorScene editor) : Scene
{
    static readonly RectF Panel = new(340, 60, 600, 600);
    Entity name, width, height, levels;
    List<LevelEntry> entries = [];

    public override void Enter(Engine engine)
    {
        var ui = World.Res<UiState>();
        ui.Fill = Color.Hex("#31363f");
        ui.HoverFill = Color.Hex("#3b414c");
        ui.Accent = Color.Hex("#3b6fd8");
        ui.TextSize = 17;
        var level = editor.Current;
        float x = Panel.X + 24, y = Panel.Y + 70, right = Panel.X + Panel.W - 24;

        Text(x, y + 8, "Name");
        name = World.Create(new Transform(new(x + 80, y)), new TextInput(level.Name, new(right - x - 80, 36), "level name", 60));
        y += 50;
        Text(x, y + 8, "Width");
        width = World.Create(new Transform(new(x + 80, y)), new TextInput(level.Width.ToString(), new(90, 36), "", 4));
        Text(x + 190, y + 8, "Height");
        height = World.Create(new Transform(new(x + 260, y)), new TextInput(level.Height.ToString(), new(90, 36), "", 4));
        World.Create(new Transform(new(x + 370, y)), new Button("Resize", new(right - x - 370, 36), _ => Resize()));
        Text(x + 80, y + 40, "Resizing keeps the bottom-left corner. Sizes are 4-1000 tiles.", 12);
        y += 72;

        var third = (right - x - 20) / 3;
        World.Create(new Transform(new(x, y)), new Button("Save", new(third, 40), _ => Act(() => editor.Save())));
        World.Create(new Transform(new(x + third + 10, y)), new Button("Save as new", new(third, 40), _ => Act(() => editor.Save(asNew: true))));
        World.Create(new Transform(new(x + (third + 10) * 2, y)), new Button("Save & Play ▶", new(third, 40), _ => Act(editor.SaveAndPlay)));
        y += 60;

        Text(x, y + 8, "Levels");
        entries = editor.Store.List();
        var options = entries.Count > 0 ? entries.Select(e => e.Name).ToList() : ["(no levels)"];
        var open = Math.Max(0, entries.FindIndex(e => e.Id == level.Id));
        levels = World.Create(new Transform(new(x + 80, y)), new Dropdown(options, new(right - x - 80, 36), open));
        y += 46;
        var half = (right - x - 80 - 10) / 2;
        World.Create(new Transform(new(x + 80, y)), new Button("Load", new(half, 36), e => Load(e)));
        World.Create(new Transform(new(x + 80 + half + 10, y)), new Button("Delete", new(half, 36), e => Delete(e)));
        y += 56;

        World.Create(new Transform(new(x, y)), new Button("New level (Width × Height above)", new(right - x, 40), e => NewLevel(e)));
        y += 56;

        var quarter = (right - x - 30) / 4;
        World.Create(new Transform(new(x, y)), new Button("Undo", new(quarter, 36), _ => editor.Undo()));
        World.Create(new Transform(new(x + quarter + 10, y)), new Button("Redo", new(quarter, 36), _ => editor.Redo()));
        World.Create(new Transform(new(x + (quarter + 10) * 2, y)), new Button("Fit view", new(quarter, 36), e => Close(e, editor.Fit)));
        World.Create(new Transform(new(x + (quarter + 10) * 3, y)), new Button("Help", new(quarter, 36), e => Close(e, editor.ShowHelp)));
        y += 56;

        World.Create(new Transform(new(x, y)), new Button("Back to the game", new((right - x - 10) / 2, 40), e => Back(e)));
        var close = World.Create(new Transform(new(x + (right - x - 10) / 2 + 10, y)), new Button("Close menu", new((right - x - 10) / 2, 40), e => Close(e, () => { })));
        ui.Focused = close;
        Draws.Insert(0, DrawPanel);
        Updates.Add(Keys);
    }

    void Text(float x, float y, string text, float size = 16) =>
        World.Create(new Transform(new(x, y)), new Label(text, size < 16 ? Color.Hex("#8b93a1") : Color.Hex("#cfd5df"), size));

    string Field(Entity e) => World.Get<TextInput>(e).Value;

    /// <summary>The name typed in becomes the level's name before anything else happens.</summary>
    void Act(Action action)
    {
        editor.Rename(Field(name));
        action();
    }

    void Close(Engine engine, Action then)
    {
        editor.Rename(Field(name));
        engine.Scenes.Pop();
        then();
    }

    (int W, int H) Size() =>
        (int.TryParse(Field(width), out var w) ? w : editor.Current.Width, int.TryParse(Field(height), out var h) ? h : editor.Current.Height);

    void Resize()
    {
        var (w, h) = Size();
        Act(() => editor.Resize(w, h));
    }

    /// <summary>Asks first when there are unsaved changes; runs right away otherwise.</summary>
    void Discarding(Engine engine, string question, Action then)
    {
        editor.Rename(Field(name));
        if (!editor.Dirty)
        {
            then();
            return;
        }
        Ask(engine, question, then);
    }

    static void Ask(Engine engine, string question, Action yes)
    {
        engine.Scenes.Register("confirm", () => new ConfirmScene(question, _ => yes()));
        engine.Scenes.Push("confirm");
    }

    LevelEntry? Chosen() => entries.Count > 0 ? entries[World.Get<Dropdown>(levels).Selected] : null;

    void Load(Engine engine)
    {
        if (Chosen() is not { } entry)
        {
            return;
        }
        Discarding(engine, $"Discard unsaved changes and load \"{entry.Name}\"?", () =>
        {
            editor.Load(entry.Id);
            editor.CloseOver();
        });
    }

    void Delete(Engine engine)
    {
        if (Chosen() is not { } entry)
        {
            return;
        }
        Ask(engine, $"Delete the level \"{entry.Name}\"?", () =>
        {
            editor.Delete(entry.Id);
            editor.CloseOver();
        });
    }

    void NewLevel(Engine engine)
    {
        var (w, h) = Size();
        Discarding(engine, "Discard unsaved changes and start a new level?", () =>
        {
            editor.NewLevel(w, h);
            editor.CloseOver();
        });
    }

    void Back(Engine engine) => Discarding(engine, "Leave the editor without saving?", editor.Leave);

    void Keys(World w, Frame f)
    {
        var a = f.Engine.Actions;
        if (!w.Res<UiState>().ListOpen && (a.PressedByAnyone("ui_cancel") || a.PressedByAnyone("ed_menu")))
        {
            Close(f.Engine, () => { });
        }
    }

    void DrawPanel(World w, IRenderer r)
    {
        r.FillRect(new RectF(0, 0, 1280, 720), new Color(5, 8, 20, 150));
        r.FillRect(Panel, Color.Hex("#262a31"));
        r.StrokeRect(Panel, Color.Hex("#454b56"));
        r.DrawText("Level editor", new(Panel.X + 24, Panel.Y + 20), Color.White, 26);
        var state = editor.Dirty ? "● unsaved changes" : editor.Current.Id is null ? "not saved yet" : "saved";
        r.DrawText(state, new(Panel.X + Panel.W - 24 - r.MeasureText(state, 14).X, Panel.Y + 30), editor.Dirty ? Color.Hex("#f0b04a") : Color.Hex("#8b93a1"), 14);
        Icons.DrawText(w, r, "{ui_up}{ui_down} choose   {ui_confirm} press   {ui_cancel} close", new(Panel.X + 24, Panel.Y + Panel.H - 34), Color.Hex("#8b93a1"), 15);
    }
}

/// <summary>A yes/no question over everything else. Yes runs the action, which closes this (and anything else) itself.</summary>
public sealed class ConfirmScene(string question, Action<Engine> yes) : Scene
{
    static readonly RectF Box = new(390, 270, 500, 170);

    public override void Enter(Engine engine)
    {
        var ui = World.Res<UiState>();
        ui.Fill = Color.Hex("#31363f");
        ui.HoverFill = Color.Hex("#3b414c");
        World.Create(new Transform(new(Box.X + 30, Box.Y + 100)), new Button("Yes", new(200, 44), yes));
        var no = World.Create(new Transform(new(Box.X + Box.W - 230, Box.Y + 100)), new Button("No", new(200, 44), e => e.Scenes.Pop()));
        ui.Focused = no;
        Draws.Insert(0, (w, r) =>
        {
            r.FillRect(new RectF(0, 0, 1280, 720), new Color(0, 0, 0, 120));
            r.FillRect(Box, Color.Hex("#1e2433"));
            r.StrokeRect(Box, Color.Hex("#f0b04a"));
            var lines = Wrap(r, question, Box.W - 60, 19);
            for (var i = 0; i < lines.Count; i++)
            {
                r.DrawText(lines[i], new(Box.X + 30, Box.Y + 26 + i * 26), Color.White, 19);
            }
        });
        Updates.Add((w, f) =>
        {
            if (f.Engine.Actions.PressedByAnyone("ui_cancel"))
            {
                f.Engine.Scenes.Pop();
            }
        });
    }

    static List<string> Wrap(IRenderer r, string text, float width, float size)
    {
        var lines = new List<string> { "" };
        foreach (var word in text.Split(' '))
        {
            var attempt = lines[^1] == "" ? word : $"{lines[^1]} {word}";
            if (r.MeasureText(attempt, size).X > width && lines[^1] != "")
            {
                lines.Add(word);
            }
            else
            {
                lines[^1] = attempt;
            }
        }
        return lines;
    }
}
