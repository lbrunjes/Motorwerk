using Motorwerk;

namespace MotorwerkChess;

public sealed class ChessGame : IGame
{
    public string Name => "Motorwerk Chess";

    public void Init(Engine engine)
    {
        engine.Actions.Bind("left", "A", "Left", "Pad.DPadLeft", "Pad.LeftX-");
        engine.Actions.Bind("right", "D", "Right", "Pad.DPadRight", "Pad.LeftX+");
        engine.Actions.Bind("up", "W", "Up", "Pad.DPadUp", "Pad.LeftY-");
        engine.Actions.Bind("down", "S", "Down", "Pad.DPadDown", "Pad.LeftY+");
        engine.Actions.Bind("select", "Return", "Space", "Pad.South");
        engine.Actions.Bind("back", "Escape", "Pad.Back", "Pad.East", "Mouse.Right");
        engine.Actions.Bind("cycle_set", "Tab", "Pad.West");
        engine.Actions.Bind("toggle_ai", "M", "Pad.North");
        engine.Actions.Bind("reset", "R", "Pad.Start");

        engine.Scenes.Register("title", () => new TitleScene());
        engine.Scenes.Register("play", () => new PlayScene());
        engine.Scenes.Switch("title");
    }
}
