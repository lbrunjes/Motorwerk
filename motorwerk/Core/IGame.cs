namespace Motorwerk;

/// <summary>
/// The entry point every game implements. The engine finds the first public, non-abstract
/// type implementing this in game.dll (or a compiled .csproj) and creates it.
/// </summary>
public interface IGame
{
    string Name { get; }

    /// <summary>
    /// The window icon, relative to the game's assets folder. If the file isn't there the
    /// Motorwerk icon is used. (For the .exe file icon on Windows, see scripts/publish.*)
    /// </summary>
    string Icon => "icon.png";

    /// <summary>Register scenes (and anything else) here, then call <c>engine.Scenes.Switch(...)</c>.</summary>
    void Init(Engine engine);

    void OnExit(Engine engine) { }
}
