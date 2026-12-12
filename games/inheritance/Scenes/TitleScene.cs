using System.Numerics;
using Motorwerk;

namespace Inheritance;

/// <summary>The title: a burning skyline (from the cutscene's sheets), and the save slots.</summary>
public sealed class TitleScene : Scene
{
    string page = "main";

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#0b0820");
        Draws.Insert(0, Skyline);
        Build(engine);
        Updates.Add((w, f) =>
        {
            if (page != "main" && f.Engine.Actions.Pressed("ui_cancel", 0) && !w.Res<UiState>().ListOpen)
            {
                Show(f.Engine, "main");
            }
        });
    }

    void Show(Engine engine, string next)
    {
        page = next;
        foreach (var (e, _) in World.Query<Transform>().ToList())
        {
            World.Destroy(e);
        }
        Build(engine);
    }

    void Build(Engine engine)
    {
        var x = 120f;
        World.Create(new Transform(new(x, 110)), new Label("INHERITANCE", Gfx.Amber, 72));
        World.Create(new Transform(new(x + 4, 196)), new Label("They burned your family's tower. You lived.", Gfx.Cyan, 20));
        var slots = Session.SlotNames.Select(Session.Info).ToList();
        Entity? first = null;
        var y = 280f;
        Entity Add(string text, Action<Engine> click)
        {
            var e = World.Create(new Transform(new(x, y)), new Button(text, new(460, 50), click));
            y += 62;
            first ??= e;
            return e;
        }
        switch (page)
        {
            case "main":
                var latest = slots.Where(s => s.Exists).OrderByDescending(s => s.SavedAt).FirstOrDefault();
                if (latest is not null)
                {
                    Add($"Continue · {latest.Summary}", e => Continue(e, latest.Slot));
                }
                Add("New game", e => Show(e, "new"));
                if (slots.Any(s => s.Exists))
                {
                    Add("Load game", e => Show(e, "load"));
                }
                Add("Quit", e => e.Quit());
                break;
            case "new":
                World.Create(new Transform(new(x, y - 30)), new Label("Start a new heir in which slot?", Color.White, 18));
                foreach (var s in slots)
                {
                    Add($"{s.Slot}: {(s.Exists ? s.Summary + " (overwrite)" : "empty")}", e =>
                    {
                        Session.NewSave(s.Slot);
                        e.Scenes.Switch("create");
                    });
                }
                Add("Back", e => Show(e, "main"));
                break;
            default:
                foreach (var s in slots.Where(s => s.Exists))
                {
                    Add($"{s.Slot}: {s.Summary}", e => Continue(e, s.Slot));
                }
                Add("Back", e => Show(e, "main"));
                break;
        }
        World.Res<UiState>().Focused = first;
        Styles.Apply(World);
        World.Create(new Transform(new(x, 680)), new Label("Saves are JSON files in " + (Session.Engine?.Saves.Directory ?? ""), Gfx.Dim, 13));
    }

    static void Continue(Engine engine, string slot)
    {
        var store = Session.Load(slot);
        var phase = store.Game.Phase;
        if (phase is "won" or "dead")
        {
            Session.EndText = store.Game.Ending;
            engine.Scenes.Switch("end");
            return;
        }
        if (store.Game.PlayerId == 0)
        {
            engine.Scenes.Switch("create");
            return;
        }
        engine.Scenes.Switch(phase == "cutscene" ? "cutscene" : "explore");
    }

    static void Skyline(World w, IRenderer r)
    {
        var t = (float)Gfx.Engine.Time;
        var far = Gfx.Sheet("sky_far.png", Sheets.SkyW, Sheets.SkyH);
        var near = Gfx.Sheet("sky_near.png", Sheets.SkyW, Sheets.SkyH);
        var tower = Gfx.Sheet("tower.png", Sheets.TowerW, Sheets.TowerH);
        Gfx.Frame(r, far, 0, new RectF(0, 0, 1280, 720));
        Gfx.Frame(r, tower, 2 + (int)(t * 3) % 2 * 0, new RectF(860, 80, Sheets.TowerW * 2, Sheets.TowerH * 2));
        var shift = t * 20 % 1280;
        Gfx.Frame(r, near, 0, new RectF(-shift, 0, 1280, 720));
        Gfx.Frame(r, near, 0, new RectF(1280 - shift, 0, 1280, 720));
        r.FillRect(new RectF(0, 0, 640, 720), new Color(6, 4, 16, 170));
    }
}
