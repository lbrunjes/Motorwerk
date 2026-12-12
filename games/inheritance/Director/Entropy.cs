namespace Inheritance;

/// <summary>
/// Entropy sinks: running totals of the kinds of choices the player makes. The director reads them to pick
/// beats and revenge vectors, and their coarse digest is folded into generation seeds, so different play
/// styles grow different worlds from the same starting district.
/// </summary>
public static class Entropy
{
    public static readonly string[] Sinks = ["violence", "stealth", "charm", "tech", "greed", "mercy", "loyalty", "exposure"];

    public static void Record(Store s, string sink, float delta, string context)
    {
        s.Add(new Choice
        {
            Sink = sink,
            Delta = delta,
            At = s.Clock,
            Context = context,
        });
        var row = s.Db.Sinks.SingleOrDefault(x => x.Name == sink);
        if (row is null)
        {
            s.Add(new Sink
            {
                Name = sink,
                Value = delta,
            });
        }
        else
        {
            s.Put(row with { Value = row.Value + delta });
        }
    }

    public static Dictionary<string, float> Values(Store s)
    {
        var stored = s.Db.Sinks.ToDictionary(x => x.Name, x => x.Value);
        return Sinks.ToDictionary(n => n, n => stored.GetValueOrDefault(n));
    }

    /// <summary>The two strongest sinks, coarsely: similar play gives the same digest, different play a different one.</summary>
    public static string Digest(IReadOnlyDictionary<string, float> values)
    {
        var top = values.Where(kv => kv.Value >= 2).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).Take(2).Select(kv => kv.Key).ToList();
        return top.Count == 0 ? "open" : string.Join('|', top);
    }

    public static string Digest(Store s) => Digest(Values(s));

    /// <summary>The seed for generating something new: world, thing, level and the player's style so far.</summary>
    public static ulong SeedFor(Store s, params object?[] parts) => Seed.Of([Seed.FromStored(s.Game.WorldSeed), Digest(s), .. parts]);
}
