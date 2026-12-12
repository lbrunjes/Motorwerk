using System.Text.Json;
using Inheritance.Tools;

namespace Inheritance.Tests;

/// <summary>The save: JSON round trips, upgrades, a new game, and lazy expansion of the world.</summary>
public class WorldTests
{
    [Test]
    public void ASaveRoundTripsThroughJson()
    {
        using var save = Fixture.Started();
        var s = save.Store;
        LocationGen.Enter(s, s.Db.Exits.First(e => e.ToId == null));
        var json = JsonSerializer.Serialize(s.Db, Files.Save);
        var back = JsonSerializer.Deserialize<SaveData>(json, Files.Read)!;
        var player = s.Person(s.Game.PlayerId);
        var loaded = new Store(back).Person(player.Id);
        Assert.Multiple(() =>
        {
            Assert.That(JsonSerializer.Serialize(back, Files.Save), Is.EqualTo(json), "nothing lost or changed");
            Assert.That(back.NextId, Is.EqualTo(s.Db.NextId));
            Assert.That(loaded.Sheet.Skills, Is.EqualTo(player.Sheet.Skills), "the character sheet's lists survive");
            Assert.That(loaded.Sheet.Stats, Is.EqualTo(player.Sheet.Stats));
            Assert.That(loaded.Sheet.Value(Book.Current, "guns_pistol"), Is.EqualTo(player.Sheet.Value(Book.Current, "guns_pistol")));
            Assert.That(back.Places.Select(p => p.Tiles), Is.EqualTo(s.Db.Places.Select(p => p.Tiles)));
        });
    }

    [Test]
    public void OlderSavesAreUpgradedToTheCurrentVersion()
    {
        var old = Files.World(Fixture.Assets);
        old.Version = 0;
        Assert.Multiple(() =>
        {
            Assert.That(Store.Upgrade(old), Is.True);
            Assert.That(old.Version, Is.EqualTo(Store.CurrentVersion));
            Assert.That(Store.Upgrade(old), Is.False, "nothing to do the second time");
        });
    }

    [Test]
    public void GurpsSheetsFromVersionOneAreConverted()
    {
        // a version 1 person, as JSON: GURPS attributes, skills bought with points, a trait that no longer exists
        const string json = """
            { "Version": 1, "People": [ { "Id": 5, "Sheet": { "ST": 12, "DX": 11, "IQ": 10, "HT": 10,
              "Traits": [ { "Id": "vow_revenge", "Level": 1 }, { "Id": "hpt", "Level": 1 } ],
              "Skills": [ { "Id": "guns_pistol", "Points": 4 } ] } } ] }
            """;
        var old = JsonSerializer.Deserialize<SaveData>(json, Files.Read)!;
        Store.Upgrade(old);
        var sheet = old.People[0].Sheet;
        Assert.Multiple(() =>
        {
            Assert.That(old.Version, Is.EqualTo(Store.CurrentVersion));
            Assert.That(sheet.Ranks("guns_pistol"), Is.EqualTo(2));
            Assert.That(sheet.Traits.Select(t => t.Id), Is.EqualTo(new[] { "vow_revenge" }));
            Assert.That(sheet.Value(Book.Current, "body"), Is.EqualTo(40), "attributes don't carry over");
        });
    }

    [Test]
    public void IdsAreHandedOutOnceAcrossAllRows()
    {
        using var save = Fixture.Started();
        var db = save.Store.Db;
        var ids = db.Things.Select(t => t.Id).Concat(db.Exits.Select(e => e.Id)).Concat(db.Props.Select(p => p.Id))
            .Concat(db.Facts.Select(f => f.Id)).Concat(db.Emotions.Select(e => e.Id)).ToList();
        Assert.That(ids, Is.Unique);
        Assert.That(ids.Max(), Is.LessThan(db.NextId));
    }

    [Test]
    public void ThePrebakedWorldHasTheStory()
    {
        using var save = Fixture.Fresh();
        var s = save.Store;
        Assert.Multiple(() =>
        {
            Assert.That(s.Faction(s.Game.ParentCorpId).Destroyed, Is.True);
            Assert.That(s.NameOf(s.Game.AttackerCorpId), Is.EqualTo("Vanta Dynamics"));
            Assert.That(s.Db.Exits.Count(e => e.ToId == null), Is.GreaterThan(0), "there are unexplored ways out");
            Assert.That(s.Db.Things.Any(t => t.Name == "Mother"), Is.True);
        });
    }

    [Test]
    public void ANewGamePutsTheHeirAtTheCrashWithTheirLoadout()
    {
        using var save = Fixture.Started();
        var s = save.Store;
        var player = s.Person(s.Game.PlayerId);
        var gear = Inventory.Held(s, player.Id).Select(i => i.DefId).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(s.Game.Phase, Is.EqualTo("playing"));
            Assert.That(player.PlaceId, Is.EqualTo(s.Game.StartPlaceId));
            Assert.That(gear, Is.SupersetOf(new[] { "pistol", "suit", "medkit" }));
            Assert.That(Inventory.Weapon(s, player.Id)?.Def.Id, Is.EqualTo("pistol"), "the weapon is in hand");
            Assert.That(s.Db.People.Count(p => p.Role == "drone" && p.PlaceId == player.PlaceId), Is.GreaterThanOrEqualTo(1));
        });
    }

    [Test]
    public void AnExitIsGeneratedOnceAndLinkedBothWays()
    {
        using var save = Fixture.Started();
        var s = save.Store;
        var exit = s.Db.Exits.First(e => e.ToId == null);
        var places = s.Db.Places.Count();
        var place = LocationGen.Enter(s, exit);
        var linked = s.Db.Exits.Single(e => e.Id == exit.Id);
        Assert.Multiple(() =>
        {
            Assert.That(s.Db.Places.Count(), Is.EqualTo(places + 1));
            Assert.That(linked.ToId, Is.EqualTo(place.Id));
            Assert.That(s.Db.Exits.Any(e => e.FromId == place.Id && e.ToId == exit.FromId), Is.True, "the way back");
            Assert.That(LocationGen.Enter(s, linked).Id, Is.EqualTo(place.Id), "entering again doesn't make a new place");
            Assert.That(s.Db.Places.Count(), Is.EqualTo(places + 1));
            Assert.That(LocationGen.Walkable(LocationGen.Tile(place, linked.ToX, linked.ToY)), Is.True, "you arrive on floor");
        });
    }

    [Test]
    public void TheSameWorldSeedGrowsTheSamePlaces()
    {
        using var a = Fixture.Started(worldSeed: 1234);
        using var b = Fixture.Started(worldSeed: 1234);
        using var c = Fixture.Started(worldSeed: 999);
        string Grow(Store s)
        {
            var exit = s.Db.Exits.Where(e => e.ToId == null).OrderBy(e => e.Id).First();
            var place = LocationGen.Enter(s, exit);
            return place.Template + place.Tiles;
        }
        var first = Grow(a.Store);
        Assert.Multiple(() =>
        {
            Assert.That(Grow(b.Store), Is.EqualTo(first));
            Assert.That(Grow(c.Store), Is.Not.EqualTo(first));
        });
    }

    [Test]
    public void ThePlayersPathChangesWhatGrows()
    {
        using var calm = Fixture.Started(worldSeed: 1234);
        using var violent = Fixture.Started(worldSeed: 1234);
        Entropy.Record(violent.Store, "violence", 10, "test");
        Assert.That(Entropy.Digest(violent.Store), Is.Not.EqualTo(Entropy.Digest(calm.Store)));
        Assert.That(Entropy.SeedFor(violent.Store, "place", 1), Is.Not.EqualTo(Entropy.SeedFor(calm.Store, "place", 1)));
    }

    [Test]
    public void InterestDeepensPeople()
    {
        using var save = Fixture.Started();
        var s = save.Store;
        var stranger = s.Db.People.First(p => p.Role == "npc");
        var before = s.Thing(stranger.Id).Detail;
        for (var i = 0; i < 10; i++)
        {
            Interest.Touch(s, stranger.Id);
        }
        Assert.That(s.Thing(stranger.Id).Detail, Is.GreaterThan(before));
    }

    [Test]
    public void AQuestTargetWhoEscapesTurnsUpAgainAndDropsWhatTheQuestWants()
    {
        using var save = Fixture.Started();
        var s = save.Store;
        var here = LocationGen.Enter(s, s.Db.Exits.First(e => e.ToId == null && e.Template == "sewer"));
        var kill = QuestGen.Kill(s, new Rng(5), null, "enforcer", "hideout", "Test Hit", "Find {target}.", 100, "");
        var fetch = QuestGen.Fetch(s, new Rng(6), null, "shard", "alley", "Test Fetch", "Get the shard.", 100, "");
        var target = PersonGen.Embody(s, kill.TargetId!.Value, new Rng(7), "squad", here.Id, 2.5f, 3.5f, 2, "hostile");
        s.Put(kill with { Pending = "" });
        Inventory.Stow(s, s.Db.Items.Single(i => i.Id == fetch.TargetId), target.Id);

        Quests.Escaped(s, target.Id, here.Id, 2.5f, 3.5f);
        var shard = s.Db.Items.Single(i => i.Id == fetch.TargetId);
        Assert.Multiple(() =>
        {
            Assert.That(s.Db.Quests.Single(q => q.Id == kill.Id).Pending, Is.EqualTo(here.Template), "they go to ground somewhere like here");
            Assert.That(s.Db.Exits.Any(e => e.ToId == null && e.Template is "sewer" or "alley"), Is.True, "and there is a way (sewers are off alleys) to find them");
            Assert.That((shard.HolderId, shard.Slot, shard.GX, shard.GY), Is.EqualTo(((int?)here.Id, "ground", 2, 3)), "the shard falls where they ran");
        });
    }

    [Test]
    public void GreeblesAreSeededAndStayOffExits()
    {
        using var save = Fixture.Started();
        var s = save.Store;
        var place = LocationGen.Enter(s, s.Db.Exits.First(e => e.ToId == null && e.Template == "alley"));
        var seed = (long)s.Thing(place.Id).Seed;
        var exits = s.Db.Exits.Where(e => e.FromId == place.Id).Select(e => (e.X, e.Y)).ToHashSet();
        var greebles = TileDetail.Greebles(place, seed, exits);
        Assert.Multiple(() =>
        {
            Assert.That(greebles, Is.Not.Empty, "an alley has some");
            Assert.That(TileDetail.Greebles(place, seed, exits), Is.EqualTo(greebles), "the same every visit");
            Assert.That(greebles.Select(g => ((int)MathF.Round(g.X), (int)MathF.Round(g.Y))).Intersect(exits), Is.Empty, "never on an exit");
            Assert.That(greebles.All(g => g.Frame >= 0 && g.Frame < Sheets.FloorGreebles.Length + Sheets.WallGreebles.Length), Is.True);
            Assert.That(greebles.Where(g => g.Frame >= Sheets.FloorGreebles.Length).All(g => g.Rotation == 0), Is.True, "walls stay upright");
        });
    }
}
