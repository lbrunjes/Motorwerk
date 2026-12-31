using Motorwerk;

namespace tests;

public class LogAndDiscoverTests
{
    [Test]
    public void LogKeepsThePreviousRun()
    {
        using var dir = new TempDir();
        Log.Start(dir.Path);
        Log.Info("first run");
        new Logger("Space Game").Warn("low fuel");
        Log.Start(dir.Path);
        Log.Error("second run", new InvalidOperationException("boom"));
        Log.Stop();

        var current = File.ReadAllText(dir.File("motorwerk.log"));
        var previous = File.ReadAllText(dir.File("motorwerk.previous.log"));
        Assert.That(previous, Does.Contain("first run").And.Contain("WARN  [Space Game] low fuel"));
        Assert.That(current, Does.Contain("ERROR [engine] second run").And.Contain("boom").And.Not.Contain("first run"));
        Assert.That(current, Does.Contain($"Motorwerk {Log.EngineVersion}").And.Contain("OS:").And.Contain("Runtime:"));
        Assert.That(Log.EngineVersion, Is.EqualTo("0.1.3"));
    }

    [Test]
    public void DiscoverListsGamesWithTheirOwnDetails()
    {
        using var dir = new TempDir();
        void Build(string folder, string source)
        {
            Directory.CreateDirectory(dir.File(folder));
            File.WriteAllText(dir.File($"{folder}/{folder}.csproj"), $"<Project><PropertyGroup><AssemblyName>{folder}</AssemblyName></PropertyGroup></Project>");
            File.WriteAllText(dir.File($"{folder}/Code.cs"), source);
            File.WriteAllBytes(dir.File($"games/{folder}/{folder}.dll"), GameLoader.Compile(dir.File($"{folder}/{folder}.csproj")).Pe);
        }
        Directory.CreateDirectory(dir.File("games/rocket"));
        Directory.CreateDirectory(dir.File("games/helper"));
        Build("rocket", """
            [assembly: System.Reflection.AssemblyTitle("Rocket Race")]
            [assembly: System.Reflection.AssemblyCompany("Ada")]
            [assembly: System.Reflection.AssemblyDescription("Fly to the moon")]
            [assembly: System.Reflection.AssemblyInformationalVersion("2.1.0+abc123")]
            [assembly: System.Reflection.AssemblyVersion("3.4.0.0")]
            public class Rocket : Motorwerk.IGame
            {
                public string Name => "Rocket";
                public void Init(Motorwerk.Engine engine) { }
            }
            """);
        Build("helper", "public class NotAGame { }");
        File.WriteAllText(dir.File("games/broken.dll"), "not really a dll");

        var games = GameCatalog.Discover(dir.File("games"), dir.File("missing"));
        Assert.That(games, Has.Count.EqualTo(1));
        Assert.That(games[0] with { SandboxProblems = [] }, Is.EqualTo(new GameInfo(dir.File("games/rocket/rocket.dll"), "Rocket Race", "2.1.0", "Ada", "Fly to the moon", [], new(SignatureStatus.Unsigned), "3.4.0.0")));
        Assert.That(games[0].Sandboxed, games[0].SandboxProblems.FirstOrDefault());
        Assert.That(GameLoader.Load(games[0].Path).Game.Name, Is.EqualTo("Rocket"), "what discover lists, the loader can load");
    }

    [Test]
    public void PickingAGameAndPressingPlayLaunchesIt()
    {
        using var dir = new TempDir();
        var unsigned = new SignatureInfo(SignatureStatus.Unsigned);
        var games = new List<GameInfo>
        {
            new(dir.File("a.dll"), "Alpha", "1.0", "", "", [], unsigned),
            new(dir.File("b.dll"), "Beta", "2.0", "Bo", "b game", ["System.IO.File"], unsigned),
        };
        var engine = TestEngine.Create(dir);
        new GamePicker(games, [dir.Path]).Init(engine);
        engine.Update(0.016f);
        var world = engine.Scenes.Current!.World;
        Entity Find(string text) => world.Query<Button>().Single(b => b.A.Text.Contains(text)).Entity;

        Assert.That(world.Get<Button>(Find("Alpha")).Text, Does.StartWith("▶"), "the first game starts selected");
        world.Get<Button>(Find("Beta")).OnClick!(engine);
        Assert.That(world.Get<Button>(Find("Beta")).Text, Is.EqualTo("▶ Beta   v2.0   by Bo"));
        Assert.That(world.Get<Button>(Find("Alpha")).Text, Does.Not.StartWith("▶"));

        var play = Find("Play");
        world.Get<Button>(play).OnClick!(engine);
        Assert.That(engine.Running, "Beta isn't sandboxed, so the first press only warns");
        Assert.That(world.Get<Button>(play).Text, Is.EqualTo("Run anyway"));
        Assert.That(world.Query<Label>().Any(l => l.A.Value.Contains("isn't sandboxed")));

        world.Get<Button>(play).OnClick!(engine);
        Assert.That(engine.NextGame, Is.EqualTo(dir.File("b.dll")));
        Assert.That(engine.Running, Is.False);
    }

    [Test]
    public void DiscoverShowsEachGamesIconFromItsZipOrAssetsFolder()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("g.csproj"), "<Project><PropertyGroup><AssemblyName>g</AssemblyName></PropertyGroup></Project>");
        File.WriteAllText(dir.File("G.cs"), "public class G : Motorwerk.IGame { public string Name => \"g\"; public void Init(Motorwerk.Engine e) { } }");
        var pe = GameLoader.Compile(dir.File("g.csproj")).Pe;
        foreach (var name in new[] { "zipped", "loose", "plain" })
        {
            Directory.CreateDirectory(dir.File($"games/{name}"));
            File.WriteAllBytes(dir.File($"games/{name}/{name}.dll"), pe);
        }
        using (var zip = System.IO.Compression.ZipFile.Open(dir.File("games/zipped/zipped.zip"), System.IO.Compression.ZipArchiveMode.Create))
        {
            using var stream = zip.CreateEntry("assets/icon.png").Open();
            stream.Write([1, 2, 3]);
        }
        Directory.CreateDirectory(dir.File("games/loose/assets"));
        File.WriteAllBytes(dir.File("games/loose/assets/icon.png"), [4, 5]);

        var games = GameCatalog.Discover(dir.File("games")).ToDictionary(g => Path.GetFileNameWithoutExtension(g.Path));
        Assert.That(games["zipped"].Icon, Is.EqualTo(new byte[] { 1, 2, 3 }));
        Assert.That(games["loose"].Icon, Is.EqualTo(new byte[] { 4, 5 }));
        Assert.That(games["plain"].Icon, Is.Null);

        var engine = TestEngine.Create(dir);
        new GamePicker([.. games.Values], [dir.Path]).Init(engine);
        engine.Update(0.016f);
        var world = engine.Scenes.Current!.World;
        Assert.That(world.Query<Sprite>().Count(), Is.EqualTo(2), "one icon per game that has one");
        Assert.That(world.Query<Button>().Where(b => b.A.Text is not ("Quit" or "Play")).Select(b => world.Get<Transform>(b.Entity).Position.X).Distinct(),
            Is.EqualTo(new[] { 140f }), "every row moves right to make room, so they stay lined up");
    }

    [Test]
    public void TheListScrollsToReachEveryGame()
    {
        using var dir = new TempDir();
        var games = Enumerable.Range(1, 8)
            .Select(i => new GameInfo(dir.File($"g{i}.dll"), $"Game{i}", "1.0", "", "", [], new(SignatureStatus.Unsigned))).ToList();
        var engine = TestEngine.Create(dir);
        new GamePicker(games, [dir.Path]).Init(engine);
        engine.Update(0.016f);
        var world = engine.Scenes.Current!.World;
        var rows = world.Query<Button>().Where(b => b.A.Text is not ("Quit" or "Play")).Select(b => b.Entity).ToList();
        string[] Shown() => [.. world.Query<Button>().Where(b => b.A.Size.X > 1 && b.A.Text.Contains("Game")).OrderBy(b => world.Get<Transform>(b.Entity).Position.Y).Select(b => b.A.Text)];
        string More() => string.Join(" ", world.Query<Label>().Select(l => l.A.Value).Where(v => v.StartsWith("▲") || v.StartsWith("▼")));

        Assert.That(rows, Has.Count.EqualTo(8), "every game gets a row");
        Assert.That(Shown(), Is.EqualTo(new[] { "▶ Game1   v1.0", "Game2   v1.0", "Game3   v1.0", "Game4   v1.0", "Game5   v1.0" }));
        Assert.That(More(), Is.EqualTo("▼ 3 more"));

        for (var i = 0; i < 7; i++)
        {
            engine.Input.Keys[(int)Key.Down] = true;
            engine.Update(0.016f);
            engine.Input.BeginFrame();
            engine.Input.Keys[(int)Key.Down] = false;
            engine.Update(0.016f);
            engine.Input.BeginFrame();
        }
        Assert.That(Shown(), Is.EqualTo(new[] { "Game4   v1.0", "Game5   v1.0", "Game6   v1.0", "Game7   v1.0", "▶ Game8   v1.0" }), "down reaches the last game and scrolls it into view");
        Assert.That(More(), Is.EqualTo("▲ 3 more"));
        Assert.That(world.Query<Button>().Where(b => b.A.Size.X > 1 && b.A.Text.Contains("Game")).Select(b => world.Get<Transform>(b.Entity).Position.Y),
            Is.EquivalentTo(new[] { 120f, 216f, 312f, 408f, 504f }), "the shown games fill the usual five places");

        engine.Input.MouseWheel = 1;
        engine.Update(0.016f);
        engine.Input.BeginFrame();
        Assert.That(Shown()[^1], Is.EqualTo("Game8   v1.0"), "the wheel moves the highlight up");
        Assert.That(Shown()[^2], Is.EqualTo("▶ Game7   v1.0"));
    }

    [Test]
    public void SandboxedGamesStartWithOnePress()
    {
        using var dir = new TempDir();
        var engine = TestEngine.Create(dir);
        new GamePicker([new(dir.File("a.dll"), "Alpha", "1.0", "", "", [], new(SignatureStatus.Unsigned))], [dir.Path]).Init(engine);
        engine.Update(0.016f);
        var world = engine.Scenes.Current!.World;
        world.Query<Button>().Single(b => b.A.Text == "Play").A.OnClick!(engine);
        Assert.That(engine.NextGame, Is.EqualTo(dir.File("a.dll")));
    }

    [Test]
    public void UpdateCheckReadsReleaseTags()
    {
        Assert.That(UpdateCheck.Parse("v0.1.7"), Is.EqualTo(new Version(0, 1, 7)));
        Assert.That(UpdateCheck.Parse("1.2.0-beta+abc"), Is.EqualTo(new Version(1, 2, 0)));
        Assert.That(UpdateCheck.Parse("V2"), Is.EqualTo(new Version(2, 0)));
        Assert.That(UpdateCheck.Parse("nightly"), Is.Null);
        Assert.That(UpdateCheck.Parse("v0.1.10") > UpdateCheck.Parse("0.1.9"), Is.True);
    }
}
