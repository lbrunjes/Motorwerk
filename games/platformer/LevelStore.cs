using Motorwerk;

namespace Platformer;

/// <summary>
/// One level in the store's list, in play order. <paramref name="Slot"/> is the save slot (file name) holding it:
/// "level-&lt;id&gt;" for levels made in the game, or the name of a file that was copied into the save folder.
/// </summary>
public sealed record LevelEntry(int Id, string Name, int Width, int Height, DateTime UpdatedAt, string? Slot = null);

/// <summary>The store's list of levels, in play order, and the id the next new level gets.</summary>
public sealed record LevelIndex(List<LevelEntry> Levels, int NextId);

/// <summary>
/// Every level is a save slot in the game's save folder, as the same JSON a level file uses, and the "levels"
/// slot keeps the play order. Levels come from both:
/// - the list, for levels made or saved in the game;
/// - the folder: any level file copied in (from the web version, or another player) joins the end of the list,
///   and a level whose file was deleted leaves it.
/// When there is no list yet, the levels in assets/levels/ (in the order of its index.json) are copied in.
/// </summary>
public sealed class LevelStore(Engine engine)
{
    const string IndexSlot = "levels";

    static string Slot(int id) => $"level-{id}";

    static string SlotOf(LevelEntry entry) => entry.Slot ?? Slot(entry.Id);

    /// <summary>The levels in play order. Seeds the store from the game's assets the first time.</summary>
    public List<LevelEntry> List() => Index().Levels;

    public Level? Load(int id)
    {
        var slot = Index().Levels.FirstOrDefault(l => l.Id == id) is { } entry ? SlotOf(entry) : Slot(id);
        return engine.Saves.Load<LevelFile>(slot) is { } file && file.Problem() is null ? Level.FromFile(file, id) : null;
    }

    /// <summary>
    /// Saves a level: updates it if it has an id that's still in the store, otherwise adds it at the end of the
    /// play order. Returns the saved level (with its id), or an error message.
    /// </summary>
    public (Level? Saved, string? Error) Save(Level level)
    {
        var file = level.ToFile() with { Name = level.Name.Trim() };
        if (file.Problem() is { } problem)
        {
            return (null, problem);
        }
        var index = Index();
        var existing = index.Levels.FindIndex(l => l.Id == level.Id);
        if (index.Levels.Any(l => l.Id != level.Id && string.Equals(l.Name, file.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return (null, $"A level named \"{file.Name}\" already exists");
        }
        var id = existing >= 0 ? level.Id!.Value : FreeId(index);
        var slot = existing >= 0 ? SlotOf(index.Levels[existing]) : Slot(id);
        var entry = new LevelEntry(id, file.Name, file.Width, file.Height, DateTime.UtcNow, slot);
        var levels = index.Levels.ToList();
        if (existing >= 0)
        {
            levels[existing] = entry;
        }
        else
        {
            levels.Add(entry);
        }
        engine.Saves.Save(slot, file);
        engine.Saves.Save(IndexSlot, new LevelIndex(levels, Math.Max(index.NextId, id + 1)));
        return (level with { Name = file.Name, Id = id }, null);
    }

    /// <summary>Removes a level from the list and deletes its file, including a file that was copied in.</summary>
    public void Delete(int id)
    {
        var index = Index();
        var slot = index.Levels.FirstOrDefault(l => l.Id == id) is { } entry ? SlotOf(entry) : Slot(id);
        engine.Saves.Save(IndexSlot, index with { Levels = [.. index.Levels.Where(l => l.Id != id)] });
        if (engine.Saves.Exists(slot))
        {
            engine.Saves.Delete(slot);
        }
    }

    /// <summary>The level after this one in play order, wrapping round; null if this one isn't in the store.</summary>
    public int? After(int? id)
    {
        var levels = List();
        var i = levels.FindIndex(l => l.Id == id);
        return i < 0 ? null : levels[(i + 1) % levels.Count].Id;
    }

    /// <summary>An id that isn't used, and whose "level-&lt;id&gt;" slot isn't taken by a file copied in.</summary>
    int FreeId(LevelIndex index)
    {
        var id = Math.Max(index.NextId, index.Levels.Select(l => l.Id + 1).DefaultIfEmpty(1).Max());
        while (engine.Saves.Exists(Slot(id)))
        {
            id++;
        }
        return id;
    }

    LevelIndex Index()
    {
        if (engine.Saves.Load<LevelIndex>(IndexSlot) is { } index)
        {
            return Sync(index);
        }
        // An empty store: copy in the levels that ship with the game, in the order of assets/levels/index.json.
        var seeded = new LevelIndex([], 1);
        engine.Saves.Save(IndexSlot, seeded);
        foreach (var name in engine.Assets.Json<string[]>("levels/index.json") ?? [])
        {
            var file = engine.Assets.Json<LevelFile>($"levels/{name}");
            if (file?.Problem() is { } problem)
            {
                engine.Log.Warn($"Skipping seed level {name}: {problem}");
                continue;
            }
            if (file is not null)
            {
                Save(Level.FromFile(file));
                engine.Log.Info($"Seeded level {file.Name} from {name}");
            }
        }
        return engine.Saves.Load<LevelIndex>(IndexSlot) ?? seeded;
    }

    /// <summary>
    /// Brings the list up to date with the save folder: drops levels whose file is gone and adds level files that
    /// were copied in. Only files that say they're platformer levels count; other saves are left alone.
    /// </summary>
    LevelIndex Sync(LevelIndex index)
    {
        var kept = index.Levels.Where(l => engine.Saves.Exists(SlotOf(l))).ToList();
        foreach (var gone in index.Levels.Except(kept))
        {
            engine.Log.Info($"Level {gone.Name} left the list: {SlotOf(gone)}.json is gone");
        }
        var known = kept.Select(SlotOf).ToHashSet();
        var synced = index with { Levels = kept };
        foreach (var slot in engine.Saves.Slots().Where(s => s != IndexSlot && !known.Contains(s)))
        {
            if (engine.Saves.Load<LevelFile>(slot) is not { Format: LevelFile.FormatName } file)
            {
                continue;
            }
            if (file.Problem() is { } problem)
            {
                engine.Log.Warn($"Can't use level file {slot}.json: {problem}");
                continue;
            }
            var id = FreeId(synced);
            var entry = new LevelEntry(id, file.Name.Trim(), file.Width, file.Height, DateTime.UtcNow, slot);
            synced = new LevelIndex([.. synced.Levels, entry], id + 1);
            engine.Log.Info($"Found level {entry.Name} in {slot}.json");
        }
        if (synced.Levels.Count != index.Levels.Count || synced.Levels.Except(index.Levels).Any())
        {
            engine.Saves.Save(IndexSlot, synced);
        }
        return synced;
    }
}
