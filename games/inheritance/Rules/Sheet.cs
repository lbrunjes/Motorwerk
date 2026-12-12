using System.Collections.Immutable;

namespace Inheritance;

/// <summary>A stat's value, a skill's ranks or a trait's level.</summary>
public sealed record Rank(string Id, int Level);

/// <summary>
/// A character sheet: only what was chosen (stats moved off their start, skill ranks, traits). Everything else
/// (derived values, skill chances, point totals) is worked out from the <see cref="Book"/> by <see cref="Stats"/>.
/// </summary>
public sealed record Sheet
{
    public ImmutableList<Rank> Stats { get; init; } = [];
    public ImmutableList<Rank> Skills { get; init; } = [];
    public ImmutableList<Rank> Traits { get; init; } = [];
}

public static class Stats
{
    public static int Trait(this Sheet s, string id) => s.Traits.FirstOrDefault(t => t.Id == id)?.Level ?? 0;

    public static bool Has(this Sheet s, string id) => s.Trait(id) > 0;

    public static int Ranks(this Sheet s, string id) => s.Skills.FirstOrDefault(k => k.Id == id)?.Level ?? 0;

    /// <summary>A stat as bought, before trait modifiers: its start value unless the sheet moved it.</summary>
    public static int BaseStat(this Sheet s, Book book, string id) =>
        s.Stats.FirstOrDefault(k => k.Id == id)?.Level ?? book.Stat(id)?.Start ?? 0;

    /// <summary>What traits (per level) and anything extra (carried tools) add to a value.</summary>
    public static int Mods(this Sheet s, Book book, string id) =>
        s.Traits.Sum(t => book.Traits.GetValueOrDefault(t.Id)?.Mods?.GetValueOrDefault(id) * t.Level ?? 0);

    /// <summary>
    /// The value of anything by id: a stat, a derived value (hp, dodge, move, ...) or a skill's chance in percent.
    /// Unknown ids are 0, so new data can name values before any rule reads them.
    /// </summary>
    public static int Value(this Sheet s, Book book, string id, int extra = 0)
    {
        var mods = s.Mods(book, id) + extra;
        if (book.Stat(id) is not null)
        {
            return s.BaseStat(book, id) + mods;
        }
        if (book.Derived.TryGetValue(id, out var d))
        {
            var sum = d.Base + (d.From?.Sum(f => s.Value(book, f.Key) * f.Value) ?? 0);
            return (int)Math.Floor(sum) + mods;
        }
        if (book.Skills.TryGetValue(id, out var k))
        {
            var ranks = s.Ranks(id);
            var start = ranks > 0 || !k.Trained ? s.Value(book, k.Stat) / 2 : 0;
            return start + ranks * book.Creation.RankValue + mods;
        }
        return mods;
    }

    /// <summary>Encumbrance 0 (none) to 4 (very heavy) as carried weight passes 1, 1.5, 2 and 2.5 times Carry; 5 can't move.</summary>
    public static int Encumbrance(this Sheet s, Book book, double carried)
    {
        var carry = Math.Max(1, s.Value(book, "carry"));
        double[] limits = [1, 1.5, 2, 2.5, 3];
        for (var i = 0; i < limits.Length; i++)
        {
            if (carried <= carry * limits[i])
            {
                return i;
            }
        }
        return 5;
    }

    /// <summary>Move after encumbrance: 100%, 80%, 60%, 40%, 20% (at least 1), or 0 when overloaded.</summary>
    public static int Move(this Sheet s, Book book, int encumbrance) =>
        encumbrance >= 5 ? 0 : Math.Max(1, (int)(s.Value(book, "move") * (1 - 0.2 * encumbrance)));

    /// <summary>Creation points spent: stat steps above start, skill ranks and traits (flaws count negative).</summary>
    public static int Points(this Sheet s, Book book)
    {
        var c = book.Creation;
        var stats = book.Stats.Sum(d => (s.BaseStat(book, d.Id) - d.Start) / c.StatStep * c.StatCost);
        var skills = s.Skills.Sum(k => k.Level * c.RankCost);
        var traits = s.Traits.Sum(t => book.Traits.GetValueOrDefault(t.Id)?.Cost * t.Level ?? 0);
        return stats + skills + traits;
    }

    public static int FlawPoints(this Sheet s, Book book) =>
        s.Traits.Sum(t => book.Traits.TryGetValue(t.Id, out var d) && d.Cost < 0 ? d.Cost * t.Level : 0);

    public static Sheet WithStat(this Sheet s, string id, int value) =>
        s with { Stats = s.Stats.RemoveAll(k => k.Id == id).Add(new(id, value)) };

    public static Sheet WithTrait(this Sheet s, string id, int level) =>
        s with { Traits = level <= 0 ? s.Traits.RemoveAll(t => t.Id == id) : s.Traits.RemoveAll(t => t.Id == id).Add(new(id, level)) };

    public static Sheet WithSkill(this Sheet s, string id, int ranks) =>
        s with { Skills = ranks <= 0 ? s.Skills.RemoveAll(k => k.Id == id) : s.Skills.RemoveAll(k => k.Id == id).Add(new(id, ranks)) };
}
