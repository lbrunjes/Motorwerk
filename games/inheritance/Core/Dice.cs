namespace Inheritance;

/// <summary>
/// The session's source of real randomness: GURPS rolls, loot, haggling, encounter chances, new world seeds.
/// Not saved. Rules and combat take a Dice so tests can pass a seeded one.
/// </summary>
public sealed class Dice(int? seed = null)
{
    readonly Random random = seed is { } s ? new Random(s) : new Random();

    public static Dice Session { get; set; } = new();

    /// <summary>n six-sided dice, e.g. Roll(3) for a GURPS success roll.</summary>
    public int Roll(int n)
    {
        var total = 0;
        for (var i = 0; i < n; i++)
        {
            total += random.Next(1, 7);
        }
        return total;
    }

    public int Range(int min, int max) => random.Next(min, Math.Max(min, max));

    public bool Chance(double p) => random.NextDouble() < p;

    public double Unit() => random.NextDouble();

    public T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];

    public long NextSeed() => random.NextInt64();
}
