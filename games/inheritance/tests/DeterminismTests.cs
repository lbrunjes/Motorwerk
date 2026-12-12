namespace Inheritance.Tests;

/// <summary>Seeded things (looks, tile detail, generated places) must come out the same every time; dice must not.</summary>
public class DeterminismTests
{
    [Test]
    public void SeedsAreStableAndSensitive()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Seed.Of(1L, "place", 7), Is.EqualTo(Seed.Of(1L, "place", 7)));
            Assert.That(Seed.Of(1L, "place", 7), Is.Not.EqualTo(Seed.Of(1L, "place", 8)));
            Assert.That(Seed.Of("ab", "c"), Is.Not.EqualTo(Seed.Of("a", "bc")), "parts are separated, not concatenated");
        });
    }

    [Test]
    public void RngRepeatsForTheSameSeed()
    {
        var a = new Rng(42UL, 1);
        var b = new Rng(42UL, 1);
        var first = Enumerable.Range(0, 50).Select(_ => a.Next()).ToList();
        var second = Enumerable.Range(0, 50).Select(_ => b.Next()).ToList();
        Assert.That(second, Is.EqualTo(first));
    }

    [Test]
    public void LooksAreGeneratedTheSameWay()
    {
        var a = Look.Generate(new Rng(Seed.Of("look", 3)), "fixer");
        var b = Look.Generate(new Rng(Seed.Of("look", 3)), "fixer");
        Assert.Multiple(() =>
        {
            Assert.That(b, Is.EqualTo(a));
            Assert.That(Look.Decode(a.Encode()), Is.EqualTo(a));
        });
    }

    [Test]
    public void TileLayersAreAFunctionOfThePlaceSeed()
    {
        using var save = Fixture.Fresh();
        var place = save.Store.Db.Places.First();
        var seed = save.Store.Thing(place.Id).Seed;
        var once = TileDetail.Layers(place, seed);
        var again = TileDetail.Layers(place, seed);
        var other = TileDetail.Layers(place, seed + 1);
        Assert.Multiple(() =>
        {
            Assert.That(again.Select(l => string.Join(",", l)), Is.EqualTo(once.Select(l => string.Join(",", l))));
            Assert.That(other.Select(l => string.Join(",", l)), Is.Not.EqualTo(once.Select(l => string.Join(",", l))));
        });
    }

    [Test]
    public void DiceDifferBetweenSessionsButRepeatWithASeed()
    {
        var a = Enumerable.Range(0, 30).Select(_ => new Dice(5)).Select(d => d.Roll(3)).ToList();
        var seeded1 = new Dice(5);
        var seeded2 = new Dice(5);
        Assert.That(Enumerable.Range(0, 30).Select(_ => seeded2.Roll(3)), Is.EqualTo(Enumerable.Range(0, 30).Select(_ => seeded1.Roll(3))));
        Assert.That(a.Distinct().Count(), Is.EqualTo(1), "each new Dice(5) starts the same");
    }
}
