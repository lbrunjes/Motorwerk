using Inheritance.Tools;

namespace Inheritance.Tests;

/// <summary>Shared setup: the game's rule book, and fresh in-memory copies of the prebaked world to play in.</summary>
[SetUpFixture]
public sealed class Fixture
{
    public static string Assets { get; private set; } = "";

    [OneTimeSetUp]
    public void LoadBook()
    {
        for (var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "assets");
            if (File.Exists(Path.Combine(candidate, "world", "start.json")))
            {
                Assets = candidate;
                break;
            }
        }
        Assert.That(Assets, Is.Not.Empty, "can't find games/inheritance/assets");
        Book.Current = Files.Book(Assets);
    }

    /// <summary>The prebaked world (assets/world/start.json), loaded as the game loads it.</summary>
    public static TestSave Fresh() => new(Files.World(Assets));

    /// <summary>A save open for one test. Disposing it does nothing: it only lives in memory.</summary>
    public sealed class TestSave(SaveData data) : IDisposable
    {
        public Store Store { get; } = new(data);

        public void Dispose()
        {
        }
    }

    /// <summary>A new game in a fresh world: a pistol-carrying heir at the crash site.</summary>
    public static TestSave Started(long worldSeed = 77)
    {
        var world = Fresh();
        var sheet = new Sheet()
            .WithStat("reflex", 50)
            .WithTrait("vow_revenge", 1)
            .WithSkill("guns_pistol", 3);
        var hero = new Hero("Test Heir", sheet, new Look(0, 0, 0, 0, 0, 0, -1), ["pistol", "suit", "medkit"]);
        Setup.Begin(world.Store, hero, worldSeed, new Tuning());
        Setup.Start(world.Store);
        return world;
    }
}
