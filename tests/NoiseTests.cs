using Motorwerk;

namespace tests;

public class NoiseTests
{
    static IEnumerable<(float X, float Y)> Grid() =>
        from i in Enumerable.Range(-50, 100) from j in Enumerable.Range(-50, 100) select (i * 0.37f, j * 0.41f);

    [Test]
    public void SameSeedGivesSameNoiseOtherSeedsDiffer()
    {
        var a = new Noise(7);
        Assert.That(Grid().All(p => a.Sample(p.X, p.Y) == new Noise(7).Sample(p.X, p.Y)));
        Assert.That(Grid().Count(p => a.Sample(p.X, p.Y) != new Noise(8).Sample(p.X, p.Y)), Is.GreaterThan(9000));
    }

    [Test]
    public void StaysInRangeAndUsesIt()
    {
        var noise = new Noise(123);
        var values = Grid().Select(p => noise.Sample(p.X, p.Y)).ToList();
        var fractal = Grid().Select(p => noise.Fractal(p.X, p.Y, octaves: 6)).ToList();
        Assert.That(values.Concat(fractal).All(v => v is >= -1 and <= 1));
        Assert.That(values.Min(), Is.LessThan(-0.6f));
        Assert.That(values.Max(), Is.GreaterThan(0.6f));
        Assert.That(values.Average(), Is.EqualTo(0).Within(0.1));
    }

    [Test]
    public void IsSmooth()
    {
        var noise = new Noise(5);
        Assert.That(Grid().All(p => MathF.Abs(noise.Sample(p.X, p.Y) - noise.Sample(p.X + 0.001f, p.Y)) < 0.02f));
    }

    [Test]
    public void OneOctaveIsPlainSampleAndMoreAddDetail()
    {
        var noise = new Noise(9);
        Assert.That(noise.Fractal(1.3f, 2.7f, octaves: 1), Is.EqualTo(noise.Sample(1.3f, 2.7f)));
        Assert.That(noise.Fractal(1.3f, 2.7f, octaves: 4), Is.Not.EqualTo(noise.Sample(1.3f, 2.7f)));
    }
}
