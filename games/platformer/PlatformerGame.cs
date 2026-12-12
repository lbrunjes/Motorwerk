using Motorwerk;

namespace Platformer;

/// <summary>
/// Platformer: a local co-op platformer for up to 8 players (pads, plus two players sharing the keyboard).
/// Everyone must reach a goal to finish a level. Levels are made in the built-in editor and kept in the save folder.
/// </summary>
public sealed class PlatformerGame : IGame
{
    public string Name => "Platformer";

    public void Init(Engine engine)
    {
        Controls.Bind(engine);
        EditorScene.Bind(engine);
        engine.Scenes.Register("play", () => new PlayScene());
        engine.Scenes.Switch("play");
    }
}
