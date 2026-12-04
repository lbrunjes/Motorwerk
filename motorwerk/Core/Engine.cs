using System.Numerics;

namespace Motorwerk;

/// <summary>
/// Everything a game can reach: config, settings, saves, assets, input, scenes and the renderer.
/// Platform-independent so it can be driven by tests as well as the SDL host.
/// </summary>
public sealed class Engine
{
    public EngineConfig Config { get; }
    public IRenderer Renderer { get; }
    public IAudio Audio { get; }
    public Assets Assets { get; }
    public GameSettings Settings { get; }
    public SaveStore Saves { get; }
    public InputState Input { get; } = new();
    public ActionMap Actions { get; }
    public SceneManager Scenes { get; } = new();
    public double Time { get; private set; }
    public bool Running { get; private set; } = true;
    public Vector2 ScreenSize => new(Config.Width, Config.Height);

    /// <summary>
    /// The font used for text that doesn't pick one. Starts as the bundled Sarasa Gothic
    /// (or motorwerk.json "font"); set it in Init to use your own, e.g. <c>engine.Assets.Font("comic.ttf")</c>.
    /// </summary>
    public Font? DefaultFont
    {
        get => Renderer.DefaultFont;
        set => Renderer.DefaultFont = value;
    }

    public Engine(EngineConfig config, IRenderer renderer, Assets assets, GameSettings settings, SaveStore saves, IAudio? audio = null)
    {
        (Config, Renderer, Assets, Settings, Saves) = (config, renderer, assets, settings, saves);
        Audio = audio ?? new NullAudio();
        Actions = new(Input);
        // Menu actions used by the built-in UI. Games add their own with engine.Actions.Bind(...).
        Actions.Bind("ui_up", "Up", "Pad.DPadUp", "Pad.LeftY-");
        Actions.Bind("ui_down", "Down", "Tab", "Pad.DPadDown", "Pad.LeftY+");
        Actions.Bind("ui_confirm", "Return", "Pad.South");
        Actions.Load(settings.Get<Dictionary<int, Dictionary<string, string[]>>>("bindings", []));
    }

    public void Quit() => Running = false;

    /// <summary>Runs one update of the top scene, applying any scene changes before and after.</summary>
    public void Update(float dt)
    {
        Time += dt;
        Scenes.Apply(this);
        if (Scenes.Current is { } scene)
        {
            var frame = new Frame(this, dt, Time);
            foreach (var system in scene.Updates.ToArray())
                system(scene.World, frame);
        }
        Scenes.Apply(this);
    }

    /// <summary>Draws every scene on the stack, bottom first, so pushed scenes act as overlays.</summary>
    public void Draw()
    {
        Renderer.Clear(Scenes.Current?.Background ?? Color.Black);
        foreach (var scene in Scenes.Stack)
        {
            foreach (var system in scene.Draws)
                system(scene.World, Renderer);
        }
    }
}
