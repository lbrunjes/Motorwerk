namespace Inheritance.Tests;

/// <summary>Levels: wherever you come in, you stand on open floor and can walk to every other way out.</summary>
public class LevelTests
{
    [Test]
    public void EveryArrivalIsOpenAndReachesEveryExit([Values(1, 7, 77, 404, 1234, 2077, 4242, 31337, 90210, 123456)] long seed)
    {
        using var save = Fixture.Started(seed);
        var s = save.Store;
        // every way a template can be reached (a grate to a sewer, stairs to deeper tunnels, ...), cut into the start place
        var start = s.Place(s.Game.PlaceId);
        var routes = LocationGen.Templates.Values.SelectMany(t => t.Exits).Select(o => (o.Template, o.Kind)).Distinct().ToList();
        var rng = new Rng(seed);
        foreach (var (template, kind) in routes)
        {
            start = LocationGen.AddExit(s, start, template, rng.Fork(template, kind), kind);
        }
        // then wander outward through whatever exits appear
        for (var i = 0; i < 250 && s.Db.Exits.FirstOrDefault(e => e.ToId == null) is { } exit; i++)
        {
            LocationGen.Enter(s, exit);
        }
        var problems = s.Db.Places.SelectMany(p => Problems(s, p)).ToList();
        Assert.That(problems, Is.Empty);
    }

    [Test]
    public void ASealedExitFromAnOldSaveIsRepaired()
    {
        using var save = Fixture.Started();
        var s = save.Store;
        var exit = s.Db.Exits.First(e => e.ToId == null);
        var place = LocationGen.Enter(s, exit);
        var back = s.Db.Exits.Single(e => e.FromId == place.Id && e.ToId == exit.FromId);
        // the old bug: the way back cut into the bottom wall with rock all round, and the arrival on top of it
        var tiles = place.Tiles.ToCharArray();
        tiles[back.Y * place.Width + back.X] = '#';
        var sealedAt = (X: place.Width / 2, Y: place.Height - 1);
        foreach (var (dx, dy) in new[] { (0, 0), (-1, 0), (1, 0), (0, -1), (-1, -1), (1, -1) })
        {
            tiles[(sealedAt.Y + dy) * place.Width + sealedAt.X + dx] = '#';
        }
        tiles[sealedAt.Y * place.Width + sealedAt.X] = 'D';
        place = s.Put(place with { Tiles = new string(tiles) });
        s.Put(back with
        {
            X = sealedAt.X,
            Y = sealedAt.Y,
        });
        s.Put(s.Db.Exits.Single(e => e.Id == exit.Id) with
        {
            ToX = sealedAt.X,
            ToY = sealedAt.Y,
        });

        place = LocationGen.Repair(s, place);
        Assert.That(Problems(s, place), Is.Empty);
    }

    /// <summary>What's wrong with a place: exits with no floor beside them, arrivals not on open floor, exits you can't walk to.</summary>
    static IEnumerable<string> Problems(Store s, Place place)
    {
        var name = $"{place.Template} #{place.Id}";
        var solid = s.Db.Props.Where(p => p.PlaceId == place.Id && LocationGen.SolidProps.Contains(p.Kind)).Select(p => (p.X, p.Y)).ToHashSet();
        bool Open(int x, int y) => LocationGen.Tile(place, x, y) is '.' or ',' && !solid.Contains((x, y));
        var outs = s.Db.Exits.Where(e => e.FromId == place.Id).ToList();
        var ins = s.Db.Exits.Where(e => e.ToId == place.Id).ToList();
        foreach (var e in outs)
        {
            if (LocationGen.Tile(place, e.X, e.Y) != 'D')
            {
                yield return $"{name}: {e.Kind} exit at {e.X},{e.Y} isn't marked";
            }
            if (!new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.Any(d => Open(e.X + d.Item1, e.Y + d.Item2)))
            {
                yield return $"{name}: {e.Kind} exit at {e.X},{e.Y} is sealed in";
            }
        }
        foreach (var e in ins)
        {
            if (!Open(e.ToX, e.ToY))
            {
                yield return $"{name}: arriving by {e.Kind} lands on '{LocationGen.Tile(place, e.ToX, e.ToY)}' at {e.ToX},{e.ToY}";
            }
        }
        if (ins.Count == 0)
        {
            yield break;
        }
        // walk (no diagonals, like the collision) from the first arrival
        var from = (ins[0].ToX, ins[0].ToY);
        var reached = new HashSet<(int, int)> { from };
        var queue = new Queue<(int X, int Y)>([from]);
        while (queue.Count > 0)
        {
            var (x, y) = queue.Dequeue();
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var next = (x + dx, y + dy);
                // exits are stepped onto, not through
                if (LocationGen.Tile(place, x + dx, y + dy) == 'D')
                {
                    reached.Add(next);
                }
                else if (Open(x + dx, y + dy) && reached.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }
        foreach (var e in outs.Where(e => !reached.Contains((e.X, e.Y))))
        {
            yield return $"{name}: can't walk from the arrival at {from} to the {e.Kind} exit at {e.X},{e.Y}";
        }
        foreach (var e in ins.Where(e => !reached.Contains((e.ToX, e.ToY))))
        {
            yield return $"{name}: the arrival by {e.Kind} at {e.ToX},{e.ToY} is cut off";
        }
    }
}
