using System.Numerics;
using Motorwerk;

namespace Inheritance;

/// <summary>The in-game menu: resume, save, back to the title, quit.</summary>
public sealed class MenuScene : Scene
{
    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#07060d");
        var screen = engine.ScreenSize;
        var x = screen.X / 2 - 170;
        World.Create(new Transform(new(x, 200)), new Label("PAUSED", Gfx.Cyan, 40));
        var resume = World.Create(new Transform(new(x, 280)), new Button("Resume", new(340, 52), e => e.Scenes.Pop()));
        World.Create(new Transform(new(x, 345)), new Button("Save", new(340, 52), e =>
        {
            Session.Explore?.Flush();
            Session.Save();
            World.Create(new Transform(new(x, 600)), new Label($"Saved to {Session.Slot}.", Gfx.Good, 18));
        }));
        World.Create(new Transform(new(x, 410)), new Button("Save and quit to title", new(340, 52), e =>
        {
            Session.Explore?.Flush();
            Session.Save();
            Session.Close();
            e.Scenes.Switch("title");
        }));
        World.Create(new Transform(new(x, 475)), new Button("Quit game", new(340, 52), e =>
        {
            Session.Explore?.Flush();
            Session.Save();
            Session.Close();
            e.Quit();
        }));
        World.Res<UiState>().Focused = resume;
        Styles.Apply(World);
        Updates.Add((w, f) =>
        {
            if (f.Engine.Actions.Pressed("ui_cancel", 0) || f.Engine.Actions.Pressed("menu", 0))
            {
                f.Engine.Scenes.Pop();
            }
        });
        Draws.Insert(0, (w, r) => r.FillRect(new RectF(0, 0, screen.X, screen.Y), new Color(0, 0, 0, 170)));
    }
}

/// <summary>Death or revenge: the ending text, then back to the title.</summary>
public sealed class EndScene : Scene
{
    public override void Enter(Engine engine)
    {
        var won = Session.Store?.Game.Phase == "won";
        Background = won ? Color.Hex("#1a1206") : Color.Hex("#12040a");
        var screen = engine.ScreenSize;
        World.Create(new Transform(new(120, 150)), new Label(won ? "INHERITANCE CLAIMED" : "THE LINE ENDS", won ? Gfx.Amber : Gfx.Danger, 48));
        var y = 250f;
        foreach (var line in Gfx.Wrap(Session.EndText, screen.X - 240, 24))
        {
            World.Create(new Transform(new(120, y)), new Label(line, Color.White, 24));
            y += 34;
        }
        if (Session.Store is { } s)
        {
            var sinks = Entropy.Values(s);
            var path = string.Join(", ", sinks.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).Take(3).Select(kv => kv.Key));
            if (path == "")
            {
                path = "not yet chosen";
            }
            World.Create(new Transform(new(120, y + 30)), new Label($"{ExploreScene.ClockText(s.Game.Clock)} · your path: {path}", Gfx.Dim, 18));
        }
        var back = World.Create(new Transform(new(120, screen.Y - 140)), new Button("Back to title", new(340, 52), e =>
        {
            Session.Close();
            e.Scenes.Switch("title");
        }));
        World.Res<UiState>().Focused = back;
        Styles.Apply(World);
    }
}

/// <summary>The game's look for the engine's UI widgets.</summary>
public static class Styles
{
    public static void Apply(World w)
    {
        var ui = w.Res<UiState>();
        ui.Fill = new Color(24, 20, 44, 255);
        ui.HoverFill = new Color(48, 36, 84, 255);
        ui.Border = Color.Hex("#3a4a6b");
        ui.FocusBorder = Gfx.Cyan;
        ui.Accent = Color.Hex("#ff4fa3");
        ui.TextSize = 18;
    }
}
