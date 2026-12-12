namespace Inheritance;

/// <summary>
/// PCG32: the deterministic generator for content (looks, layering, names, maps, lore). Its sequence is part of
/// the save format, so it is written here rather than relying on System.Random's algorithm.
/// Use <see cref="Dice"/> for things that should be truly random (combat rolls, loot, haggling).
/// </summary>
public sealed class Rng
{
    ulong state;
    readonly ulong increment;

    public Rng(ulong seed, ulong stream = 54)
    {
        increment = (stream << 1) | 1;
        state = 0;
        Next();
        state += seed;
        Next();
    }

    public Rng(params object?[] parts) : this(Seed.Of(parts)) { }

    public uint Next()
    {
        var old = state;
        state = unchecked(old * 6364136223846793005UL + increment);
        var xorShifted = (uint)(((old >> 18) ^ old) >> 27);
        var rot = (int)(old >> 59);
        return (xorShifted >> rot) | (xorShifted << (-rot & 31));
    }

    /// <summary>An integer in [min, max).</summary>
    public int Range(int min, int max)
    {
        if (max <= min)
        {
            return min;
        }
        return min + (int)(Next() % (uint)(max - min));
    }

    public double Unit() => Next() / 4294967296.0;

    public float Range(float min, float max) => min + (float)Unit() * (max - min);

    public bool Chance(double p) => Unit() < p;

    public T Pick<T>(IReadOnlyList<T> items) => items[Range(0, items.Count)];

    public T Weighted<T>(IReadOnlyList<(T Item, double Weight)> items)
    {
        var total = items.Sum(i => Math.Max(0, i.Weight));
        var roll = Unit() * total;
        foreach (var (item, weight) in items)
        {
            roll -= Math.Max(0, weight);
            if (roll < 0)
            {
                return item;
            }
        }
        return items[^1].Item;
    }

    /// <summary>A child generator for a named sub-task, so adding draws to one part doesn't shift another.</summary>
    public Rng Fork(params object?[] label) => new(Seed.Of([Next(), .. label]));

    public List<T> Shuffle<T>(IEnumerable<T> items)
    {
        var list = items.ToList();
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }
}
