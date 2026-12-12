namespace Inheritance;

// The save file's rows. Each is a record with init-only properties so systems change them with `with`
// and write them back through Store.Put. Place, Person, Item, Faction and Quest share their Id with a Thing:
// a Thing is anything the player can take an interest in, so facts, emotions and events can point at any of them.

public sealed record GameState : IRow<GameState>
{
    public GameState WithId(int id) => this with { Id = id };

    public int Id { get; init; } = 1;
    public long WorldSeed { get; init; }
    /// <summary>Game time in minutes since the crash.</summary>
    public double Clock { get; init; }
    public int PlayerId { get; init; }
    public int PlaceId { get; init; }
    /// <summary>"template", "cutscene", "playing", "won" or "dead".</summary>
    public string Phase { get; init; } = "template";
    public string Ending { get; init; } = "";
    public int ParentCorpId { get; init; }
    public int AttackerCorpId { get; init; }
    public int StartPlaceId { get; init; }
}

public sealed record Thing : IRow<Thing>
{
    public Thing WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    /// <summary>"place", "person", "item", "faction", "quest" or "prop".</summary>
    public string Kind { get; init; } = "";
    public string Name { get; init; } = "";
    public long Seed { get; init; }
    /// <summary>How far it has been generated: 0 = a stub with a name, higher levels add detail.</summary>
    public int Detail { get; init; }
    /// <summary>How much the player has interacted with it; crossing thresholds raises Detail.</summary>
    public int Interest { get; init; }
    /// <summary>How important the director has made it to the plot.</summary>
    public int Importance { get; init; }
    /// <summary>Whether the player has seen or heard of it (shows in the journal and "ask about").</summary>
    public bool Known { get; init; }
    public double CreatedAt { get; init; }
}

public sealed record Place : IRow<Place>
{
    public Place WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    public string Template { get; init; } = "";
    public string Biome { get; init; } = "street";
    public int Width { get; init; }
    public int Height { get; init; }
    /// <summary>One character per tile, row by row: see <see cref="Tiles"/>.</summary>
    public string Tiles { get; init; } = "";
    public int? ParentId { get; init; }
    public string District { get; init; } = "";
    public bool Visited { get; init; }
    /// <summary>0..1: how run-down it looks; drives decals.</summary>
    public float Wear { get; init; }
}

public sealed record Exit : IRow<Exit>
{
    public Exit WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    public int FromId { get; init; }
    /// <summary>Null until the player first uses it: then the place behind it is generated.</summary>
    public int? ToId { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    /// <summary>"door", "backdoor", "grate", "ladder", "street", "stairs" or "gate".</summary>
    public string Kind { get; init; } = "door";
    public string Label { get; init; } = "";
    /// <summary>The template to generate behind it.</summary>
    public string Template { get; init; } = "";
    public int ToX { get; init; }
    public int ToY { get; init; }
    public bool Locked { get; init; }
}

public sealed record Prop : IRow<Prop>
{
    public Prop WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    public int PlaceId { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    /// <summary>"crate", "terminal", "counter", "bed", "sign", "wreck", "vending", "plant"...</summary>
    public string Kind { get; init; } = "";
    /// <summary>The Thing it is, once someone takes an interest (lore attaches to it).</summary>
    public int? ThingId { get; init; }
    public bool Searched { get; init; }
}

public sealed record Person : IRow<Person>
{
    public Person WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    public int? PlaceId { get; init; }
    public float X { get; init; }
    public float Y { get; init; }
    public string Occupation { get; init; } = "";
    /// <summary>"player", "drone", "npc", "shopkeeper", "guard", "squad" or "boss".</summary>
    public string Role { get; init; } = "npc";
    public int? FactionId { get; init; }
    /// <summary>Encoded <see cref="Look"/>: which sprite-sheet layers draw them.</summary>
    public string Look { get; init; } = "";
    public Sheet Sheet { get; init; } = new();
    public int Injury { get; init; }
    public bool Alive { get; init; } = true;
    public int Money { get; init; }
    /// <summary>"calm", "hostile", "ally" or "fleeing".</summary>
    public string Stance { get; init; } = "calm";
    /// <summary>For drones: the model ("hover", "crawler", "quad").</summary>
    public string Model { get; init; } = "";
}

public sealed record Item : IRow<Item>
{
    public Item WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    public string DefId { get; init; } = "";
    /// <summary>Who or what holds it: a person, a prop, or a place (lying on the ground).</summary>
    public int? HolderId { get; init; }
    /// <summary>"pack" (grid), "hand", "body", "head", "stock" (shop), "ground" or "prop".</summary>
    public string Slot { get; init; } = "pack";
    public int GX { get; init; }
    public int GY { get; init; }
    public bool Rotated { get; init; }
    public int Condition { get; init; } = 100;
    public int Shots { get; init; }
}

public sealed record Faction : IRow<Faction>
{
    public Faction WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    /// <summary>"corp", "gang", "police" or "fixers".</summary>
    public string Type { get; init; } = "corp";
    public string Sector { get; init; } = "";
    public int Wealth { get; init; }
    /// <summary>How hard they are hunting the player.</summary>
    public int Heat { get; init; }
    public int? HqId { get; init; }
    public int? LeaderId { get; init; }
    /// <summary>"parent", "attacker", "rival" or "neutral".</summary>
    public string Role { get; init; } = "neutral";
    public bool Destroyed { get; init; }
}

public sealed record Membership : IRow<Membership>
{
    public Membership WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    public int PersonId { get; init; }
    public int FactionId { get; init; }
    public string Rank { get; init; } = "member";
}

/// <summary>One piece of backstory: "subject predicate object", with readable text.</summary>
public sealed record Fact : IRow<Fact>
{
    public Fact WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    public int SubjectId { get; init; }
    public string Predicate { get; init; } = "";
    public int? ObjectId { get; init; }
    public string Text { get; init; } = "";
    public bool Revealed { get; init; }
    public double At { get; init; }
}

public sealed record WorldEvent : IRow<WorldEvent>
{
    public WorldEvent WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    public string Kind { get; init; } = "";
    public int? ActorId { get; init; }
    public int? TargetId { get; init; }
    public int? PlaceId { get; init; }
    public double At { get; init; }
    public string Text { get; init; } = "";
}

/// <summary>Plutchik's eight basic emotions.</summary>
public enum Feeling
{
    Joy,
    Trust,
    Fear,
    Surprise,
    Sadness,
    Disgust,
    Anger,
    Anticipation,
}

/// <summary>One entry on a relationship's emotion stack. Its weight halves every HalfLife hours.</summary>
public sealed record Emotion : IRow<Emotion>
{
    public Emotion WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    public int HolderId { get; init; }
    public int TargetId { get; init; }
    public Feeling Kind { get; init; }
    public float Intensity { get; init; }
    public float HalfLife { get; init; } = 24;
    public int? CauseId { get; init; }
    public double At { get; init; }
}

/// <summary>A choice the player made, recorded against an entropy sink.</summary>
public sealed record Choice : IRow<Choice>
{
    public Choice WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    public string Sink { get; init; } = "";
    public float Delta { get; init; }
    public double At { get; init; }
    public string Context { get; init; } = "";
}

public sealed record Sink : IRow<Sink>
{
    public Sink WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    public string Name { get; init; } = "";
    public float Value { get; init; }
}

public sealed record Quest : IRow<Quest>
{
    public Quest WithId(int id) => this with { Id = id };

    public int Id { get; init; }
    public string Template { get; init; } = "";
    public int? GiverId { get; init; }
    /// <summary>The Thing the goal is about (a person to deal with, an item to fetch, a place to reach).</summary>
    public int? TargetId { get; init; }
    /// <summary>"kill", "fetch", "deliver", "visit", "talk" or "hack".</summary>
    public string Goal { get; init; } = "";
    /// <summary>The revenge vector it advances ("" for side work).</summary>
    public string Vector { get; init; } = "";
    public int Stage { get; init; }
    /// <summary>"offered", "active", "done" or "failed".</summary>
    public string State { get; init; } = "offered";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public int Reward { get; init; }
    /// <summary>The place template where the target will appear the next time one is generated ("" once placed).</summary>
    public string Pending { get; init; } = "";
    /// <summary>The pending target waits until the city has at least this many places (revenge leads take some finding).</summary>
    public int After { get; init; }
}

public sealed record DirectorState : IRow<DirectorState>
{
    public DirectorState WithId(int id) => this with { Id = id };

    public int Id { get; init; } = 1;
    public float Tension { get; init; }
    public double LastBeat { get; init; }
    public int Beats { get; init; }
    public string LastKind { get; init; } = "";
    /// <summary>The revenge vector the player is leaning towards ("" until one emerges).</summary>
    public string Vector { get; init; } = "";
}
