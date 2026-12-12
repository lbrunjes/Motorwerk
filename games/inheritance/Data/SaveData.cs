namespace Inheritance;

/// <summary>A row in the save: it has an id, and can be copied with a new one (given out when it's added).</summary>
public interface IRow<T> where T : IRow<T>
{
    int Id { get; }

    T WithId(int id);
}

/// <summary>
/// Everything in one save game, as plain lists of records. The engine writes it to the slot as JSON
/// (engine.Saves); the prebaked world ships the same shape as assets/world/start.json. Adding a field to a record
/// needs nothing else (old saves get its default); anything more goes in <see cref="Store.Upgrade"/>.
/// </summary>
public sealed class SaveData
{
    public int Version { get; set; }
    public DateTime SavedAt { get; set; }
    /// <summary>The next id handed out by <see cref="Store.Add{T}"/>; ids are unique across all lists.</summary>
    public int NextId { get; set; } = 1;
    public List<GameState> Games { get; set; } = [];
    public List<Thing> Things { get; set; } = [];
    public List<Place> Places { get; set; } = [];
    public List<Exit> Exits { get; set; } = [];
    public List<Prop> Props { get; set; } = [];
    public List<Person> People { get; set; } = [];
    public List<Item> Items { get; set; } = [];
    public List<Faction> Factions { get; set; } = [];
    public List<Membership> Memberships { get; set; } = [];
    public List<Fact> Facts { get; set; } = [];
    public List<WorldEvent> Events { get; set; } = [];
    public List<Emotion> Emotions { get; set; } = [];
    public List<Choice> Choices { get; set; } = [];
    public List<Sink> Sinks { get; set; } = [];
    public List<Quest> Quests { get; set; } = [];
    public List<DirectorState> Director { get; set; } = [];
}

/// <summary>What the title screen shows for a slot, saved beside it so listing slots doesn't read whole worlds.</summary>
public sealed record SlotSummary(string Name, string Place, int Hours, string Phase, DateTime SavedAt);
