using System.Numerics;
using Motorwerk;

namespace Inheritance.Tests;

/// <summary>New game, save, list and load through the engine's own Assets and SaveStore, as the game does them.</summary>
public class SessionTests
{
    sealed class NoRenderer : IRenderer
    {
        public Font? DefaultFont { get; set; }
        public void Clear(Color color) { }
        public void FillRect(RectF rect, Color color) { }
        public void StrokeRect(RectF rect, Color color) { }
        public void DrawTexture(Texture texture, RectF? source, RectF dest, float rotation = 0, bool flipX = false) { }
        public void DrawText(string text, Vector2 position, Color color, float size = 16, Font? font = null) { }
        public Vector2 MeasureText(string text, float size = 16, Font? font = null) => Vector2.Zero;
        public Texture LoadTexture(byte[] data, string name) => new(1, 1, 1);
    }

    string folder = "";

    [SetUp]
    public void StartEngine()
    {
        folder = Directory.CreateTempSubdirectory("inheritance-session-").FullName;
        var renderer = new NoRenderer();
        Session.Engine = new Engine(new EngineConfig(), renderer, new Assets(Fixture.Assets, null, renderer),
            GameSettings.Load(Path.Combine(folder, "game.settings.json")), new SaveStore(Path.Combine(folder, "saves")));
    }

    [TearDown]
    public void StopEngine()
    {
        Session.Close();
        Session.Engine = null;
        Directory.Delete(folder, recursive: true);
    }

    [Test]
    public void ANewGameSavesAndLoadsBack()
    {
        Assert.That(Session.Info("slot1").Exists, Is.False);
        var s = Session.NewSave("slot1");
        var sheet = new Sheet()
            .WithStat("reflex", 50)
            .WithTrait("vow_revenge", 1)
            .WithSkill("guns_pistol", 3);
        Setup.Begin(s, new Hero("Saved Heir", sheet, new Look(0, 0, 0, 0, 0, 0, -1), ["pistol", "suit"]), 5, new Tuning());
        Setup.Start(s);
        var place = LocationGen.Enter(s, s.Db.Exits.First(e => e.ToId == null));
        Session.Save();
        Assert.That(File.Exists(Path.Combine(folder, "saves", "slot1.json")), Is.True);

        var info = Session.Info("slot1");
        Assert.That(info.Exists, Is.True);
        Assert.That(info.Summary, Does.StartWith("Saved Heir · Crash Site"));

        Session.Close();
        var loaded = Session.Load("slot1");
        Assert.Multiple(() =>
        {
            Assert.That(loaded.NameOf(loaded.Game.PlayerId), Is.EqualTo("Saved Heir"));
            Assert.That(loaded.Place(place.Id).Tiles, Is.EqualTo(place.Tiles), "the generated place was saved");
            Assert.That(Inventory.Weapon(loaded, loaded.Game.PlayerId)?.Def.Id, Is.EqualTo("pistol"));
            Assert.That(loaded.Person(loaded.Game.PlayerId).Sheet.Value(Book.Current, "guns_pistol"), Is.EqualTo(55), "reflex 50 / 2 + 3 ranks");
        });
    }

    [Test]
    public void AnOldSaveIsBackedUpBeforeItIsUpgraded()
    {
        var s = Session.NewSave("slot2");
        s.Db.Version = 0;
        Session.Engine!.Saves.Save("slot2", s.Db);
        Session.Close();
        var loaded = Session.Load("slot2");
        Assert.Multiple(() =>
        {
            Assert.That(loaded.Db.Version, Is.EqualTo(Store.CurrentVersion));
            Assert.That(Session.Engine.Saves.Exists("slot2_bak"), Is.True);
        });
    }
}
