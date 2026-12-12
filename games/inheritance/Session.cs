using Motorwerk;

namespace Inheritance;

/// <summary>Tunable numbers, from config.json's "tuning" section.</summary>
public sealed record Tuning
{
    /// <summary>Game minutes that pass per real second while exploring.</summary>
    public float MinutesPerSecond { get; init; } = 0.5f;
    /// <summary>Real seconds per combat tick (one game second).</summary>
    public float TickSeconds { get; init; } = 1.0f;
    /// <summary>Tiles per second per point of Move.</summary>
    public float WalkScale { get; init; } = 0.8f;
    /// <summary>Creation points for a new heir (costs are in rules.json and traits.json).</summary>
    public int StartPoints { get; init; } = 40;
    /// <summary>Flaws can give back at most this many points.</summary>
    public int FlawLimit { get; init; } = -12;
    /// <summary>Game minutes per hit point healed naturally, out of combat.</summary>
    public float HealMinutes { get; init; } = 3;
    /// <summary>Each revenge stage's target turns up only after the city has grown by this many places per stage.</summary>
    public int LeadPlaces { get; init; } = 5;
    /// <summary>How much noise each finished revenge stage makes towards the attacker's heat, whatever the route.</summary>
    public float StageNoise { get; init; } = 5;
    public int BaseBudget { get; init; } = 1500;
    public int BudgetPerWealth { get; init; } = 2500;
    public float BeatMinutes { get; init; } = 40;
    public bool AutoPauseCombat { get; init; } = true;
    public bool AutoPauseAllyDown { get; init; } = true;
    public float Zoom { get; init; } = 2f;
}

/// <summary>What the inventory screen shows on its right: nothing (own gear), a shop's stock, or something to loot.
/// Mode is "inventory", "shop" or "loot"; Holder and Slot say whose grid.</summary>
public sealed record TradeView(int Holder, string Slot, string Mode, string Title);

/// <summary>Info about a save slot for the title screen.</summary>
public sealed record SlotInfo(string Slot, bool Exists, string Summary, DateTime SavedAt);

/// <summary>
/// The running game: the open save (a JSON file per slot, through engine.Saves), the rules book,
/// tuning and the session's dice. Scenes reach the save through here.
/// </summary>
public static class Session
{
    public static readonly string[] SlotNames = ["slot1", "slot2", "slot3"];

    public static Store? Store { get; private set; }
    public static string Slot { get; private set; } = "slot1";
    public static Tuning Tuning { get; set; } = new();
    public static Engine? Engine { get; set; }
    public static Dice Dice { get; } = Dice.Session;

    public static Store S => Store ?? throw new InvalidOperationException("No game is open.");

    // Hand-offs between the exploration scene and the overlays pushed on top of it.
    /// <summary>The exploration scene's world, so overlays (orders, inventory) can act on it while it's paused.</summary>
    public static Motorwerk.World? ExploreWorld { get; set; }
    public static ExploreScene? Explore { get; set; }
    /// <summary>Which pad flies which drone (person id → pad), kept across places.</summary>
    public static Dictionary<int, int> DronePilots { get; } = [];
    /// <summary>Per-entity movement this frame (tiles per second), set by control and AI, applied by movement.</summary>
    public static Dictionary<int, System.Numerics.Vector2> Steering { get; } = [];
    public static int TalkTo { get; set; }
    public static TradeView Trade { get; set; } = new(0, "", "inventory", "");
    public static string PauseReason { get; set; } = "";
    /// <summary>Set by overlays that changed gear or the ground: exploration reloads kits and items when it resumes.</summary>
    public static bool Dirty { get; set; }
    public static string EndText { get; set; } = "";

    static Engine E => Engine ?? throw new InvalidOperationException("No engine.");

    public static SlotInfo Info(string slot)
    {
        if (E.Saves.Load<SlotSummary>(slot + "_info") is not { } info || !E.Saves.Exists(slot))
        {
            return new(slot, false, "Empty", DateTime.MinValue);
        }
        var phase = info.Phase switch
        {
            "dead" => " — dead",
            "won" => " — avenged",
            _ => "",
        };
        return new(slot, true, $"{info.Name} · {info.Place} · {info.Hours}h{phase}", info.SavedAt);
    }

    /// <summary>Starts a fresh game in a slot from the prebaked world (assets/world/start.json). Nothing is written until <see cref="Save"/>.</summary>
    public static Store NewSave(string slot)
    {
        var data = E.Assets.Json<SaveData>("world/start.json") ?? throw new InvalidOperationException("The prebaked world (world/start.json) is missing.");
        Store.Upgrade(data);
        Slot = slot;
        Store = new Store(data);
        return Store;
    }

    /// <summary>Opens a saved game. A save from an older version is copied to &lt;slot&gt;_bak before it's upgraded.</summary>
    public static Store Load(string slot)
    {
        var data = E.Saves.Load<SaveData>(slot) ?? throw new InvalidOperationException($"Save {slot} is missing or unreadable.");
        if (data.Version < Store.CurrentVersion)
        {
            E.Saves.Save(slot + "_bak", data);
            Store.Upgrade(data);
        }
        Slot = slot;
        Store = new Store(data);
        return Store;
    }

    /// <summary>Writes the open game to its slot, with the summary the title screen lists.</summary>
    public static void Save()
    {
        if (Store is not { } store)
        {
            return;
        }
        var now = DateTime.UtcNow;
        store.Db.SavedAt = now;
        store.Db.Version = Store.CurrentVersion;
        var game = store.Game;
        E.Saves.Save(Slot, store.Db);
        E.Saves.Save(Slot + "_info", new SlotSummary(store.NameOf(game.PlayerId), store.NameOf(game.PlaceId), (int)(game.Clock / 60), game.Phase, now));
    }

    public static void Close() => Store = null;
}
