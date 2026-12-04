namespace Motorwerk;

/// <summary>
/// Seeded 2D simplex noise: smooth random hills for terrain, clouds, wobble and the like.
/// Same seed and position always give the same value. No tables, so a Noise is free to create.
/// <code>
/// var noise = new Noise(Seed: 42);
/// var height = noise.Fractal(x * 0.01f, y * 0.01f, octaves: 5); // -1..1
/// </code>
/// Smaller position scales (0.01) give big, gentle shapes; bigger ones (0.2) give busy detail.
/// </summary>
public readonly record struct Noise(int Seed = 0)
{
    const float F2 = 0.36602540378f; // (sqrt(3) - 1) / 2: squashes the square grid into triangles
    const float G2 = 0.21132486540f; // (3 - sqrt(3)) / 6: and back again

    /// <summary>One layer of noise at (x, y), between -1 and 1. Changes over roughly one unit.</summary>
    public float Sample(float x, float y) => Sample(Seed, x, y);

    /// <summary>
    /// Several layers added together ("fractal" or fBm noise), between -1 and 1. Each octave is
    /// <paramref name="lacunarity"/> times finer and <paramref name="gain"/> times weaker than the last,
    /// so more octaves add finer detail. octaves: 1 is the same as <see cref="Sample(float, float)"/>.
    /// </summary>
    public float Fractal(float x, float y, int octaves = 4, float lacunarity = 2, float gain = 0.5f)
    {
        float sum = 0, total = 0, amplitude = 1;
        for (var octave = 0; octave < Math.Max(1, octaves); octave++)
        {
            sum += amplitude * Sample(Seed + octave * 1013, x, y); // a different seed per layer hides repeats
            total += amplitude;
            amplitude *= gain;
            (x, y) = (x * lacunarity, y * lacunarity);
        }
        return sum / total;
    }

    static float Sample(int seed, float x, float y)
    {
        // Find the triangle (simplex) the point is in, then blend its three corners.
        var skew = (x + y) * F2;
        int i = (int)MathF.Floor(x + skew), j = (int)MathF.Floor(y + skew);
        var unskew = (i + j) * G2;
        float x0 = x - (i - unskew), y0 = y - (j - unskew);
        var (i1, j1) = x0 > y0 ? (1, 0) : (0, 1);
        var noise = Corner(seed, i, j, x0, y0)
            + Corner(seed, i + i1, j + j1, x0 - i1 + G2, y0 - j1 + G2)
            + Corner(seed, i + 1, j + 1, x0 - 1 + 2 * G2, y0 - 1 + 2 * G2);
        return Math.Clamp(70 * noise, -1, 1);
    }

    /// <summary>One corner's share: a random gradient from a hash of the corner, faded out by distance.</summary>
    static float Corner(int seed, int i, int j, float x, float y)
    {
        var falloff = 0.5f - x * x - y * y;
        if (falloff <= 0) return 0;
        var hash = unchecked((seed ^ (i * 501125321) ^ (j * 1136930381)) * 0x27d4eb2d);
        hash ^= hash >> 15;
        var gradient = (hash & 7) switch
        {
            0 => x + y,
            1 => x - y,
            2 => -x + y,
            3 => -x - y,
            4 => x,
            5 => -x,
            6 => y,
            _ => -y,
        };
        falloff *= falloff;
        return falloff * falloff * gradient;
    }
}
