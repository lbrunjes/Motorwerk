using Motorwerk;

namespace tests;

public class StorageTests
{
    record Progress(int Level, List<string> Items);

    [Test]
    public void EngineConfigIsCreatedWithDefaultsThenRoundTrips()
    {
        using var dir = new TempDir();
        var path = dir.File("motorwerk.json");
        var first = EngineConfig.Load(path);
        Assert.That(File.Exists(path));
        Assert.That(first, Is.EqualTo(new EngineConfig()));

        (first with { Width = 640, Fullscreen = true, Game = "my.csproj" }).Save(path);
        var loaded = EngineConfig.Load(path);
        Assert.That(loaded.Width, Is.EqualTo(640));
        Assert.That(loaded.Fullscreen);
        Assert.That(loaded.Game, Is.EqualTo("my.csproj"));
        Assert.That(File.ReadAllText(path), Does.Contain("\"width\": 640"));
    }

    [Test]
    public void OlderEngineConfigsGetDefaultsForNewKeys()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("motorwerk.json"), """{ "width": 800 }""");
        var config = EngineConfig.Load(dir.File("motorwerk.json"));
        Assert.That(config.Width, Is.EqualTo(800));
        Assert.That(config.GamesFolder, Is.EqualTo("games"));
        Assert.That(config.Deadzone, Is.EqualTo(0.2f));
    }

    [Test]
    public void GameSettingsRoundTripAndFallBack()
    {
        using var dir = new TempDir();
        var settings = GameSettings.Load(dir.File("game.settings.json"));
        settings.Set("volume", 0.5);
        settings.Set("name", "Ada");
        settings.Set("progress", new Progress(2, ["sword"]));
        settings.Save();

        var again = GameSettings.Load(dir.File("game.settings.json"));
        Assert.That(again.Get("volume", 1.0), Is.EqualTo(0.5));
        Assert.That(again.Get("name", ""), Is.EqualTo("Ada"));
        Assert.That(again.Get<Progress?>("progress", null)!.Items, Is.EqualTo(new[] { "sword" }));
        Assert.That(again.Get("missing", 7), Is.EqualTo(7));
        Assert.That(again.Get("name", 3), Is.EqualTo(3), "wrong type falls back");
    }

    [Test]
    public void SoundsLoadOnceFromTheAssetsFolder()
    {
        using var dir = new TempDir();
        File.WriteAllBytes(dir.File("coin.wav"), [0]);
        var audio = new NullAudio();
        using var assets = new Assets(dir.Path, null, new FakeRenderer(), audio);

        var coin = assets.Sound("coin.wav");
        Assert.That(assets.Sound("coin.wav"), Is.SameAs(coin));
        Assert.That(coin.Name, Is.EqualTo("coin.wav"));
        Assert.That(assets.Sound("not-there.wav").Name, Is.EqualTo("not-there.wav"), "missing sounds fall back to the engine's blip");

        audio.Play(coin);
        Assert.That(audio.Played, Is.EqualTo(new[] { coin }));
    }

    [Test]
    public void SaveStoreRoundTripsSlots()
    {
        using var dir = new TempDir();
        var saves = new SaveStore(dir.File("saves"));
        Assert.That(saves.Load<Progress>("slot1"), Is.Null);
        Assert.That(saves.Slots(), Is.Empty);

        saves.Save("slot1", new Progress(4, ["key", "map"]));
        saves.Save("slot2", new Progress(1, []));
        var loaded = saves.Load<Progress>("slot1")!;
        Assert.That(loaded.Level, Is.EqualTo(4));
        Assert.That(loaded.Items, Is.EqualTo(new[] { "key", "map" }));
        Assert.That(saves.Slots(), Is.EqualTo(new[] { "slot1", "slot2" }));

        saves.Delete("slot1");
        Assert.That(saves.Exists("slot1"), Is.False);
        Assert.Throws<ArgumentException>(() => saves.Save("../evil", 1));
    }

    [Test]
    public void SlotsCanBeFilesWrittenByOtherTools()
    {
        using var dir = new TempDir();
        var saves = new SaveStore(dir.File("saves"));
        Directory.CreateDirectory(dir.File("saves"));
        File.WriteAllText(dir.File("saves/copied-in.json"), """{ "level": 7, "items": ["lamp"] }""");
        File.WriteAllText(dir.File("saves/My Level (2).json"), "{}");

        Assert.That(saves.Slots(), Is.EqualTo(new[] { "copied-in" }), "names that can't be slots are left out");
        var loaded = saves.Load<Progress>("copied-in")!;
        Assert.That(loaded.Level, Is.EqualTo(7));
        Assert.That(loaded.Items, Is.EqualTo(new[] { "lamp" }));
    }

    [Test]
    public void SavingReplacesTheSlotInOneStep()
    {
        using var dir = new TempDir();
        var saves = new SaveStore(dir.File("saves"));
        saves.Save("slot1", new Progress(1, []));
        saves.Save("slot1", new Progress(2, ["sword"]));
        Assert.That(saves.Load<Progress>("slot1")!.Level, Is.EqualTo(2));
        Assert.That(Directory.GetFiles(dir.File("saves")).Select(Path.GetFileName), Is.EqualTo(new[] { "slot1.json" }), "no temp file left behind");
    }
}
