namespace Inheritance;

/// <summary>
/// The open save game, held in memory. Systems read the lists in <see cref="Db"/> with LINQ and write changed
/// records back with <see cref="Put{T}"/>; nothing touches the disk until <see cref="Session.Save"/>.
/// </summary>
public sealed class Store(SaveData db)
{
    /// <summary>The save format this build writes. Raise it when <see cref="Upgrade"/> gains a step.</summary>
    /// <summary>1: GURPS sheets. 2: percentile sheets (stats, skill ranks, new traits).</summary>
    public const int CurrentVersion = 2;

    public SaveData Db => db;

    /// <summary>
    /// Brings an older save up to <see cref="CurrentVersion"/>. New fields need no step (the JSON reader gives them
    /// their defaults); renames and reshaping go here, oldest first, e.g. <c>if (data.Version &lt; 2) { ... }</c>.
    /// Returns true if anything changed (the caller keeps a backup first).
    /// </summary>
    public static bool Upgrade(SaveData data)
    {
        if (data.Version >= CurrentVersion)
        {
            return false;
        }
        if (data.Version < 2)
        {
            // GURPS attributes don't carry over (everyone starts from the stat defaults); skills bought with points
            // read back as rank 0, so each becomes two ranks; traits the new rules don't have are dropped.
            var book = Book.Current;
            data.People = [.. data.People.Select(p => p with
            {
                Sheet = p.Sheet with
                {
                    Skills = [.. p.Sheet.Skills.Select(k => k.Level > 0 ? k : k with { Level = 2 })],
                    Traits = [.. p.Sheet.Traits.Where(t => book.Traits.ContainsKey(t.Id))],
                },
            })];
        }
        data.Version = CurrentVersion;
        return true;
    }

    public GameState Game => db.Games.Single();

    public DirectorState Director => db.Director.SingleOrDefault() ?? new DirectorState();

    public double Clock => Game.Clock;

    /// <summary>The list that holds rows of type T.</summary>
    List<T> Table<T>() where T : IRow<T>
    {
        object table = typeof(T).Name switch
        {
            nameof(GameState) => db.Games,
            nameof(Inheritance.Thing) => db.Things,
            nameof(Inheritance.Place) => db.Places,
            nameof(Exit) => db.Exits,
            nameof(Prop) => db.Props,
            nameof(Inheritance.Person) => db.People,
            nameof(Item) => db.Items,
            nameof(Inheritance.Faction) => db.Factions,
            nameof(Membership) => db.Memberships,
            nameof(Fact) => db.Facts,
            nameof(WorldEvent) => db.Events,
            nameof(Emotion) => db.Emotions,
            nameof(Choice) => db.Choices,
            nameof(Sink) => db.Sinks,
            nameof(Quest) => db.Quests,
            nameof(DirectorState) => db.Director,
            var other => throw new InvalidOperationException($"No table for {other}."),
        };
        return (List<T>)table;
    }

    /// <summary>Adds a row, giving it the next id if it has none (rows that share a Thing's id keep theirs).</summary>
    public T Add<T>(T row) where T : IRow<T>
    {
        if (row.Id == 0)
        {
            row = row.WithId(db.NextId);
            db.NextId++;
        }
        Table<T>().Add(row);
        return row;
    }

    public void AddRange<T>(IEnumerable<T> rows) where T : IRow<T>
    {
        foreach (var row in rows)
        {
            Add(row);
        }
    }

    /// <summary>Writes a changed record (one made with `with` from a row that was read), or adds it if it's new.</summary>
    public T Put<T>(T row) where T : IRow<T>
    {
        var table = Table<T>();
        var index = table.FindIndex(r => r.Id == row.Id);
        if (index < 0)
        {
            return Add(row);
        }
        table[index] = row;
        return row;
    }

    public void PutRange<T>(IEnumerable<T> rows) where T : IRow<T>
    {
        foreach (var row in rows)
        {
            Put(row);
        }
    }

    public void Remove<T>(T row) where T : IRow<T> => Table<T>().RemoveAll(r => r.Id == row.Id);

    /// <summary>Creates the Thing that a place, person, item, faction or quest hangs off, and returns it.</summary>
    public Thing NewThing(string kind, string name, ulong seed, int detail = 0, bool known = false) =>
        Add(new Thing
        {
            Kind = kind,
            Name = name,
            Seed = Seed.ToStored(seed),
            Detail = detail,
            Known = known,
            CreatedAt = db.Games.Select(g => g.Clock).FirstOrDefault(),
        });

    public Thing Thing(int id) => db.Things.Single(t => t.Id == id);

    public Thing? FindThing(int? id) => id is { } i ? db.Things.SingleOrDefault(t => t.Id == i) : null;

    public string NameOf(int? id) => FindThing(id)?.Name ?? "someone";

    public Person Person(int id) => db.People.Single(p => p.Id == id);

    public Place Place(int id) => db.Places.Single(p => p.Id == id);

    public Faction Faction(int id) => db.Factions.Single(f => f.Id == id);
}
