using Motorwerk;

namespace Demo;

/// <summary>
/// The demo: a title screen, a Players &amp; Controls screen (a name and key/button bindings for every
/// connected input), then a coin grab for up to 8 players in a noise-generated maze of 墙 walls.
/// Each coin adds 5 seconds (shared between the players) to the clock. Best score is saved.
/// </summary>
public sealed class DemoGame : IGame
{
    /// <summary>The actions players can rebind, with the name shown in the controls menu.</summary>
    public static readonly (string Action, string Label)[] Controls =
        [("up", "Up"), ("down", "Down"), ("left", "Left"), ("right", "Right"), ("back", "Back")];

    public string Name => "Motorwerk Demo";

    public void Init(Engine engine)
    {
        engine.Actions.Bind("up", "W", "Up", "Pad.DPadUp", "Pad.LeftY-");
        engine.Actions.Bind("down", "S", "Down", "Pad.DPadDown", "Pad.LeftY+");
        engine.Actions.Bind("left", "A", "Left", "Pad.DPadLeft", "Pad.LeftX-");
        engine.Actions.Bind("right", "D", "Right", "Pad.DPadRight", "Pad.LeftX+");
        engine.Actions.Bind("back", "Escape", "Pad.Back", "Pad.East");
        engine.Scenes.Register("title", () => new TitleScene());
        engine.Scenes.Register("players", () => new PlayersScene());
        engine.Scenes.Register("options", () => new OptionsScene());
        engine.Audio.Volume = engine.Settings.Get("volume", 1f);
        engine.Scenes.Register("play", () => new PlayScene());
        engine.Scenes.Switch("title");
    }

    /// <summary>The saved name for a player, or "P1", "P2"...</summary>
    public static string PlayerName(Engine engine, int player) =>
        engine.Settings.Get<string[]>("players", []).ElementAtOrDefault(player) is { Length: > 0 } name ? name : $"P{player + 1}";
}

public record HighScore(string Name, int Score);
