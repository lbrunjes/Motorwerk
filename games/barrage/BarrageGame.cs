using System.Collections.Immutable;
using Motorwerk;

namespace Barrage;

/// <summary>
/// BARRAGE: a turn-based artillery game for 2-8 tanks. On your turn set the angle and power, pick a weapon and fire.
/// The last tank standing wins the round; between rounds everyone spends their money on weapons.
/// </summary>
public sealed class BarrageGame : IGame
{
    public const string Title = "BARRAGE";

    /// <summary>The colours players can pick from; the first eight are the seats' starting colours.</summary>
    public static readonly Color[] PlayerColors =
        [Color.Hex("#ff5c5c"), Color.Hex("#4ea8ff"), Color.Hex("#6ee06e"), Color.Hex("#ffd84a"),
         Color.Hex("#c070ff"), Color.Hex("#ff9a3c"), Color.Hex("#40e0e0"), Color.Hex("#ff70b0"),
         Color.Hex("#ffffff"), Color.Hex("#a0a0a0"), Color.Hex("#b5ff4a"), Color.Hex("#8a6cff"),
         Color.Hex("#ff3ca0"), Color.Hex("#ffc89a"), Color.Hex("#2ec4a0"), Color.Hex("#e8d44d")];

    public static string ToHex(Color color) => $"#{color.R:x2}{color.G:x2}{color.B:x2}";

    public string Name => Title;

    public void Init(Engine engine)
    {
        engine.Actions.Bind("aim_left", "Left", "A", "Pad.LeftShoulder");
        engine.Actions.Bind("aim_right", "Right", "D", "Pad.RightShoulder");
        engine.Actions.Bind("power_up", "Up", "W", "Pad.DPadUp", "Pad.LeftY-");
        engine.Actions.Bind("power_down", "Down", "S", "Pad.DPadDown", "Pad.LeftY+");
        engine.Actions.Bind("weapon_prev", "Q", "Pad.DPadLeft");
        engine.Actions.Bind("weapon_next", "E", "Pad.DPadRight");
        // Firing needs both triggers held at once. Space counts as both, so the keyboard fires with one key.
        engine.Actions.Bind("fire_left", "Space", "Pad.LeftTrigger+");
        engine.Actions.Bind("fire_right", "Space", "Pad.RightTrigger+");
        engine.Actions.Bind("back", "Escape", "Pad.Back", "Pad.East");
        engine.Scenes.Register("title", () => new TitleScene());
        engine.Scenes.Register("setup", () => new SetupScene());
        engine.Scenes.Switch("title");
    }

    /// <summary>Scenes that need arguments are registered fresh each time with a closure, then switched to.</summary>
    public static void Go(Engine engine, string name, Func<Scene> make)
    {
        engine.Scenes.Register(name, make);
        engine.Scenes.Switch(name);
    }

    /// <summary>
    /// Which player's actions to read for a seat: their own pad if it's plugged in, otherwise player 1's
    /// keyboard and pad, so a whole match can be played passing one controller around.
    /// </summary>
    public static int InputFor(Engine engine, int seat) =>
        seat == 0 || engine.Input.Pads[seat].Connected ? seat : 0;
}

/// <summary>Numbers worth tweaking, read from "tuning" in config.json (or the player's settings file).</summary>
public record Tuning(
    float Gravity = 500,
    float PowerScale = 0.9f,
    float MaxWind = 300,
    float WindChange = 60,
    float WindDrag = 0.1f,
    float TankHealth = 100,
    float AimSpeed = 50,
    float PowerSpeed = 250,
    float SafeFall = 24,
    float FallDamage = 0.5f,
    int StartMoney = 1000,
    int RoundMoney = 400,
    int KillBonus = 1000,
    int WinBonus = 750,
    float WallBounce = 0.9f,
    float CpuThinkSeconds = 1.2f,
    float CpuErrorNormal = 70,
    float CpuErrorHard = 12,
    float GhostPower = 800);

/// <summary>
/// One kind of ammunition. A price of 0 means unlimited. Bundle is how many you get per purchase.
/// Shots fire side by side, Spread degrees apart. Dirt weapons pile up earth instead of digging it out.
/// </summary>
public record Weapon(
    string Name,
    int Price,
    int Bundle,
    float Radius,
    float Damage,
    int Shots = 1,
    float Spread = 0,
    bool Dirt = false,
    string Color = "#ffffff")
{
    public bool Unlimited => Price == 0;

    public static readonly Weapon[] Defaults =
    [
        new("Shell", 0, 0, 28, 35, Color: "#ffffff"),
        new("Heavy Shell", 400, 3, 46, 55, Color: "#ffb347"),
        new("Triple Shot", 600, 2, 26, 30, Shots: 3, Spread: 5, Color: "#7fd4ff"),
        new("Cluster", 900, 2, 20, 22, Shots: 6, Spread: 3, Color: "#ff7fbf"),
        new("Dirt Bomb", 300, 3, 60, 0, Dirt: true, Color: "#c08850"),
        new("Mega Nuke", 2000, 1, 120, 110, Color: "#b6ff5c"),
    ];
}

/// <summary>
/// What happens when a shell reaches the left or right edge of the screen: it flies off (Open), comes back in on the
/// other side (Wrap) or bounces off (Rubber). Random picks one of those at the start of each round.
/// </summary>
public enum EdgeMode { Open, Wrap, Rubber, Random }

/// <summary>No wind at all, a wind that's set at the start of each round, or one that shifts before every shot.</summary>
public enum WindMode { None, PerRound, PerShot }

/// <summary>How well CPU tanks shoot: Easy fires completely at random, Normal aims but misjudges, Hard rarely misses.</summary>
public enum CpuLevel { Easy, Normal, Hard }

/// <summary>One seat as set up before the match: the player's name, tank colour ("#rrggbb") and whether the computer plays it.</summary>
public record SeatSetup(string Name, string Color, bool Cpu);

/// <summary>Everything chosen on the setup screen, kept so "Play again" can start the same match.</summary>
public record MatchOptions(IReadOnlyList<SeatSetup> Seats, int Rounds, EdgeMode Edges, WindMode Wind, CpuLevel Cpu);

/// <summary>The game's sound effects. Each is assets/sounds/&lt;name in lower case&gt;.wav, made by tools/make-sounds.py.</summary>
public enum Sfx { Fire, BigFire, Ghost, Explode, BigExplode, Dirt, TankDie, Bounce, Wrap, Land, Turn, Win, Click, Buy, Denied, Tick }

public static class Sounds
{
    /// <summary>Plays a sound effect (the engine loads each file once and keeps it).</summary>
    public static void Play(Engine engine, Sfx sound, float volume = 1) =>
        engine.Audio.Play(engine.Assets.Sound($"sounds/{sound.ToString().ToLowerInvariant()}.wav"), volume);
}

/// <summary>A seat at the table: who's playing it and what they've earned and bought so far.</summary>
public record Commander(
    int Seat,
    string Name,
    Color Color,
    bool Cpu,
    int Money,
    ImmutableDictionary<string, int> Ammo,
    int Kills = 0,
    int Wins = 0)
{
    public int Count(Weapon weapon) => weapon.Unlimited ? int.MaxValue : Ammo.GetValueOrDefault(weapon.Name);
}

/// <summary>The whole match, passed from scene to scene: the players, the round and the rules.</summary>
public sealed class Match
{
    public required Tuning Tune { get; init; }
    public required Weapon[] Weapons { get; init; }
    public required MatchOptions Options { get; init; }
    public int Rounds => Options.Rounds;
    public List<Commander> Players { get; init; } = [];
    public int Round { get; set; } = 1;

    public static Match Start(Engine engine, MatchOptions options)
    {
        var tune = engine.Settings.Get("tuning", new Tuning());
        return new Match
        {
            Tune = tune,
            Weapons = [.. engine.Settings.Get("weapons", Weapon.Defaults.ToList())],
            Options = options,
            Players = [.. options.Seats.Select((seat, i) => new Commander(
                i,
                seat.Name.Trim() is { Length: > 0 } name ? name : seat.Cpu ? $"CPU {i + 1}" : $"Player {i + 1}",
                Color.Hex(seat.Color),
                seat.Cpu,
                tune.StartMoney,
                ImmutableDictionary<string, int>.Empty))],
        };
    }

    public void Update(Commander player) => Players[player.Seat] = player;
}
