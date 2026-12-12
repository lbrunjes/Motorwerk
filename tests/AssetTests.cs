using System.IO.Compression;
using System.Text;
using Motorwerk;

namespace tests;

public class AssetTests
{
    /// <summary>A game folder with a zip, loose assets/ and a separate engine assets/ folder.</summary>
    static (TempDir Dir, Assets Assets, FakeRenderer Renderer) Setup(bool withEngineDefaults = false)
    {
        var dir = new TempDir();
        using (var zip = ZipFile.Open(dir.File("game.zip"), ZipArchiveMode.Create))
        {
            foreach (var (name, text) in new[] { ("assets/a.txt", "zip"), ("assets/sub/b.txt", "zip b"), ("assets/../escape.txt", "nope") })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }
        Directory.CreateDirectory(dir.File("game/assets"));
        Directory.CreateDirectory(dir.File("engine/assets"));
        File.WriteAllText(dir.File("game/assets/a.txt"), "folder");
        File.WriteAllText(dir.File("game/assets/c.txt"), "folder c");
        File.WriteAllText(dir.File("engine/assets/a.txt"), "engine");
        File.WriteAllText(dir.File("engine/assets/c.txt"), "engine c");
        File.WriteAllText(dir.File("engine/assets/d.txt"), "engine d");
        File.WriteAllText(dir.File("secret.txt"), "secret");
        var renderer = new FakeRenderer();
        var engine = withEngineDefaults ? null : dir.File("engine/assets");
        return (dir, new Assets(dir.File("game/assets"), dir.File("game.zip"), renderer, new NullAudio(), engine), renderer);
    }

    [Test]
    public void ZipThenGameFolderThenEngineFolder()
    {
        var (dir, assets, _) = Setup();
        using (dir)
        using (assets)
        {
            Assert.That(assets.Text("a.txt"), Is.EqualTo("zip"));
            Assert.That(assets.Text("sub/b.txt"), Is.EqualTo("zip b"));
            Assert.That(assets.Text("sub\\b.txt"), Is.EqualTo("zip b"), "backslashes work too");
            Assert.That(assets.Text("c.txt"), Is.EqualTo("folder c"));
            Assert.That(assets.Text("d.txt"), Is.EqualTo("engine d"));
            Assert.That(assets.Exists("d.txt"));
            Assert.That(assets.Exists("nothing.txt"), Is.False);
        }
    }

    record Table(string Name, List<int> Values, int Count);

    [Test]
    public void JsonAssetsReadIntoRecords()
    {
        var (dir, assets, _) = Setup();
        using var _dir = dir;
        File.WriteAllText(dir.File("game/assets/table.json"), """
            {
              // comments and trailing commas are fine, names match in any case
              "name": "loot",
              "VALUES": [1, 2, 3],
            }
            """);
        File.WriteAllText(dir.File("game/assets/broken.json"), "{ nope");
        var table = assets.Json<Table>("table.json");
        Assert.That(table?.Name, Is.EqualTo("loot"));
        Assert.That(table?.Values, Is.EqualTo(new[] { 1, 2, 3 }));
        Assert.That(table?.Count, Is.Zero, "missing keys get defaults");
        Assert.That(assets.Json<Table>("broken.json"), Is.Null);
        Assert.That(assets.Json<Table>("nowhere.json"), Is.Null);
    }

    [Test]
    public void PathsCantLeaveAnySource()
    {
        var (dir, assets, _) = Setup();
        using (dir)
        using (assets)
        {
            Assert.Throws<UnauthorizedAccessException>(() => assets.Text("../secret.txt"));
            Assert.Throws<UnauthorizedAccessException>(() => assets.Text("../../secret.txt"));
            Assert.Throws<UnauthorizedAccessException>(() => assets.Text(dir.File("secret.txt")));
            Assert.Throws<UnauthorizedAccessException>(() => assets.Text("../escape.txt"), "nor a zip entry outside assets/");
        }
    }

    [Test]
    public void EveryKindOfAssetHasADefault()
    {
        using var logs = new TempDir();
        Log.Start(logs.Path);
        var (dir, assets, renderer) = Setup(withEngineDefaults: true);
        using (dir)
        using (assets)
        {
            var texture = assets.Texture("nope.png");
            Assert.That(assets.Texture("nope.png"), Is.SameAs(texture), "the stand-in is cached under the name asked for");
            Assert.That(renderer.Loaded.Single().Data, Is.EqualTo(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "assets/defaults/missing.png"))));

            Assert.That(assets.Font("nope.ttf"), Is.EqualTo(Font.BuiltIn));
            Assert.That(assets.Sound("nope.wav").Name, Is.EqualTo("nope.wav"));
            Assert.That(assets.Text("nope.txt"), Is.Empty);
            var sheet = assets.Sheet("nope.png", "nope.json");
            Assert.That(sheet.Frames, Is.EqualTo(new[] { new RectF(0, 0, 64, 32) }), "one frame, the whole image");
            Assert.That(sheet.Animations, Contains.Key("idle"));
        }
        Log.Stop();

        var log = File.ReadAllText(Path.Combine(logs.Path, "motorwerk.log"));
        Assert.That(log.Split('\n').Count(l => l.Contains("nope.png")), Is.EqualTo(1), "one warning per missing asset");
        Assert.That(log, Does.Contain("nope.ttf").And.Contain("nope.wav").And.Contain("nope.txt").And.Contain("nope.json"));
    }

    [Test]
    public void FontsFromAssetsCarryTheirBytes()
    {
        var (dir, assets, _) = Setup();
        using (dir)
        using (assets)
        {
            File.WriteAllBytes(dir.File("game/assets/comic.ttf"), Encoding.ASCII.GetBytes("pretend font"));
            var font = assets.Font("comic.ttf");
            Assert.That(font.Name, Is.EqualTo("comic.ttf"));
            Assert.That(font.Data, Is.EqualTo(Encoding.ASCII.GetBytes("pretend font")));
        }
    }

    [Test]
    public void ReadmeAndConfigComeFromTheRootOfTheZip()
    {
        using var dir = new TempDir();
        using (var zip = ZipFile.Open(dir.File("game.zip"), ZipArchiveMode.Create))
        {
            foreach (var (name, text) in new[] { ("README.md", "# Rocket"), ("config.json", "{ \"lives\": 3, // comments are fine\n \"speed\": 2.5 }") })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }
        using var assets = new Assets(dir.File("assets"), dir.File("game.zip"), new FakeRenderer());
        Assert.That(assets.Readme, Is.EqualTo("# Rocket"));

        File.WriteAllText(dir.File("game.settings.json"), """{ "lives": 5 }""");
        var settings = GameSettings.Load(dir.File("game.settings.json"), Encoding.UTF8.GetString(assets.GameFile("config.json")!));
        Assert.That(settings.Get("lives", 0), Is.EqualTo(5), "the player's settings win");
        Assert.That(settings.Get("speed", 0f), Is.EqualTo(2.5f), "the game's config fills in the rest");
        Assert.That(settings.Get("missing", 7), Is.EqualTo(7));

        settings.Set("name", "Ada");
        settings.Save();
        Assert.That(File.ReadAllText(dir.File("game.settings.json")), Does.Not.Contain("speed"), "defaults aren't copied into the player's file");
    }

    [Test]
    public void WithoutAZipReadmeAndConfigComeFromBesideTheGame()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("README.md"), "loose readme");
        File.WriteAllText(dir.File("config.json"), "{}");
        using var assets = new Assets(dir.File("assets"), dir.File("missing.zip"), new FakeRenderer());
        Assert.That(assets.Readme, Is.EqualTo("loose readme"));
        Assert.That(assets.GameFile("config.json"), Is.Not.Null);
        Assert.That(assets.GameFile("nope.json"), Is.Null);
    }
}
