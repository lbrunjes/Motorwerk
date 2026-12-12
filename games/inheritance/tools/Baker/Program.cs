using Inheritance;
using Inheritance.Baker;
using Inheritance.Tools;

// Finds the game's assets folder (beside this tool's project), draws the sprite sheets and bakes the start world.
// Usage: Baker [assets folder or ""] [art] [world] [bench] [playtest [seed]]
var assets = args.FirstOrDefault() is { Length: > 0 } given ? given : FindAssets();
Book.Current = Files.Book(assets);
var only = args.Skip(1).ToHashSet();

if (only.Count == 0 || only.Contains("art"))
{
    Art.BakeAll(assets);
}
if (only.Count == 0 || only.Contains("world"))
{
    var path = Path.Combine(assets, "world", "start.json");
    var store = StartWorld.Bake();
    Files.Write(path, store.Db);
    Console.WriteLine($"Baked {path}: {store.Db.Places.Count} places, {store.Db.People.Count} people, " +
        $"{store.Db.Items.Count} items, {store.Db.Exits.Count(e => e.ToId == null)} unexplored exits");
}
if (only.Contains("bench"))
{
    Bench.Run(assets);
}
if (only.Contains("playtest") || only.Contains("squads"))
{
    var numbers = args.Skip(2).Select(a => int.TryParse(a, out var n) ? n : 0).Where(n => n != 0).ToList();
    Playtest.Run(assets, numbers.FirstOrDefault(1), squads: only.Contains("squads"), batches: numbers.Skip(1).FirstOrDefault(1));
}

static string FindAssets()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
    {
        var candidate = Path.Combine(dir.FullName, "games", "inheritance", "assets");
        if (Directory.Exists(candidate))
        {
            return candidate;
        }
        if (dir.Name == "inheritance" && Directory.Exists(Path.Combine(dir.FullName, "assets")))
        {
            return Path.Combine(dir.FullName, "assets");
        }
    }
    throw new DirectoryNotFoundException("Can't find games/inheritance/assets; pass its path as the first argument.");
}
