using Motorwerk;

namespace Slash;

/// <summary>
/// //SLASH//: a left-to-right platform shooter for 1-8 players. Every player can jump, duck, slash (melee) and shoot.
/// Levels are tile grids kept in the settings file under "levels" and made in the built-in level editor.
/// </summary>
public sealed class SlashGame : IGame
{
    public const string Title = "//SLASH//";

    public static readonly Color[] PlayerColors =
        [Color.Hex("#ff5c5c"), Color.Hex("#4ea8ff"), Color.Hex("#6ee06e"), Color.Hex("#ffd84a"),
         Color.Hex("#c070ff"), Color.Hex("#ff9a3c"), Color.Hex("#40e0e0"), Color.Hex("#ff70b0")];

    /// <summary>The actions players can rebind on the Controls screen, with their column headings.</summary>
    public static readonly (string Action, string Label)[] Controls =
    [
        ("left", "Left"), ("right", "Right"), ("up", "Up / Climb"), ("down", "Down / Duck"),
        ("jump", "Jump"), ("shoot", "Shoot"), ("melee", "Slash"), ("back", "Back"),
    ];

    /// <summary>The level editor's own actions (player 1 only). It also uses jump to paint, slash to erase and shoot to pick.</summary>
    public static readonly (string Action, string Label)[] EditorControls =
        [("prev", "Prev brush"), ("next", "Next brush"), ("tool", "Next tool"), ("undo", "Undo"), ("test", "Test level")];

    public string Name => Title;

    public void Init(Engine engine)
    {
        engine.Actions.Bind("left", "A", "Left", "Pad.DPadLeft", "Pad.LeftX-");
        engine.Actions.Bind("right", "D", "Right", "Pad.DPadRight", "Pad.LeftX+");
        engine.Actions.Bind("up", "W", "Up", "Pad.DPadUp", "Pad.LeftY-");
        engine.Actions.Bind("down", "S", "Down", "Pad.DPadDown", "Pad.LeftY+");
        engine.Actions.Bind("jump", "Space", "Z", "Pad.South");
        engine.Actions.Bind("shoot", "J", "X", "Pad.West", "Mouse.Left");
        engine.Actions.Bind("melee", "K", "C", "Pad.North");
        engine.Actions.Bind("prev", "Q", "Pad.LeftShoulder");
        engine.Actions.Bind("next", "E", "Pad.RightShoulder");
        engine.Actions.Bind("tool", "T", "Pad.LeftStick");
        engine.Actions.Bind("undo", "U", "Backspace", "Pad.RightStick");
        engine.Actions.Bind("test", "F5", "Pad.Start");
        engine.Actions.Bind("back", "Escape", "Pad.East", "Pad.Back");
        engine.Audio.Volume = engine.Settings.Get("volume", 1f);
        engine.Scenes.Register("title", () => new TitleScene());
        engine.Scenes.Register("editmenu", () => new EditorMenuScene());
        engine.Scenes.Register("controls", () => new ControlsScene());
        engine.Scenes.Switch("title");
    }

    /// <summary>Scenes that need arguments are registered fresh each time with a closure, then switched to.</summary>
    public static void Go(Engine engine, string name, Func<Scene> make)
    {
        engine.Scenes.Register(name, make);
        engine.Scenes.Switch(name);
    }

    /// <summary>Plays the stored levels from the given one on (the campaign).</summary>
    public static void Play(Engine engine, int level) =>
        Go(engine, "play", () => new PlayScene(LevelStore.Load(engine), level, editing: null));
}

/// <summary>Numbers worth tweaking, read from "tuning" in config.json (or the player's settings file).</summary>
public record Tuning(
    float Gravity = 1700,
    float MaxFall = 900,
    float RunSpeed = 260,
    float JumpSpeed = 640,
    float ClimbSpeed = 170,
    float BulletSpeed = 640,
    float ShootCooldown = 0.35f,
    float RapidCooldown = 0.12f,
    float MeleeCooldown = 0.4f,
    float PowerSeconds = 15,
    float TurretSeconds = 5,
    float MonsterBulletSpeed = 300,
    float WalkerSpeed = 90,
    float PatrolSpeed = 110,
    float PatrolHop = 300,
    float PatrolRest = 0.2f,
    int PlayerHp = 3,
    float RespawnSeconds = 2,
    float ExitCountdown = 15,
    float BulletCullTiles = 2,
    float DroneSpeed = 120,
    float DroneFireSeconds = 2.5f,
    float DroneRange = 560,
    float FireSpeed = 260,
    int CrateHp = 3,
    float BlastRadius = 90,
    int BlastDamage = 3);
