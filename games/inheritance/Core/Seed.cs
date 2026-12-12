using System.Globalization;

namespace Inheritance;

/// <summary>
/// Stable 64-bit hashing for deterministic content. Never uses string.GetHashCode (randomised per process),
/// so the same parts give the same seed on every machine, run and .NET version.
/// <c>Seed.Of(world, "loc", id, "exit", 2)</c>
/// </summary>
public static class Seed
{
    const ulong FnvOffset = 14695981039346656037UL;
    const ulong FnvPrime = 1099511628211UL;

    public static ulong Of(params object?[] parts)
    {
        var hash = FnvOffset;
        foreach (var part in parts)
        {
            var text = part switch
            {
                null => "\u0000",
                IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                _ => part.ToString() ?? "",
            };
            foreach (var c in text)
            {
                hash = (hash ^ c) * FnvPrime;
            }
            hash = (hash ^ 0x1F) * FnvPrime; // separator, so ("ab","c") differs from ("a","bc")
        }
        return Mix(hash);
    }

    /// <summary>SplitMix64's finaliser: spreads FNV's weak low bits over the whole word.</summary>
    public static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>A number in [0, 1) from the parts: handy for one-off choices like a tile's decal.</summary>
    public static double Unit(params object?[] parts) => (Of(parts) >> 11) * (1.0 / (1UL << 53));

    /// <summary>Seeds are stored in saves as signed 64-bit integers.</summary>
    public static long ToStored(ulong seed) => unchecked((long)seed);

    public static ulong FromStored(long seed) => unchecked((ulong)seed);
}
