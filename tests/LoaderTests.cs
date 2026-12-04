using Motorwerk;

namespace tests;

public class LoaderTests
{
    const string Source = """
        using Motorwerk;
        namespace Kids;
        public class TinyGame : IGame
        {
            public string Name => $"Tiny {Helper.Count()}";
            public void Init(Engine engine) => engine.Scenes.Register("main", () => new Scene());
        }
        static class Helper { public static int Count() => new List<int> { 1, 2, 3 }.Sum(); }
        """;

    const string Csproj = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <AssemblyName>tiny</AssemblyName>
            <ImplicitUsings>enable</ImplicitUsings>
            <Nullable>enable</Nullable>
          </PropertyGroup>
        </Project>
        """;

    static TempDir MakeProject(string source)
    {
        var dir = new TempDir();
        File.WriteAllText(dir.File("tiny.csproj"), Csproj);
        File.WriteAllText(dir.File("TinyGame.cs"), source);
        Directory.CreateDirectory(dir.File("obj"));
        File.WriteAllText(dir.File("obj/Junk.cs"), "this is not C#");
        return dir;
    }

    [Test]
    public void LoadsAGameFromACsproj()
    {
        using var dir = MakeProject(Source);
        var loaded = GameLoader.Load(dir.File("tiny.csproj"));
        Assert.That(loaded.Game.Name, Is.EqualTo("Tiny 6"));
        Assert.That(loaded.Directory, Is.EqualTo(dir.Path));
    }

    [Test]
    public void LoadsAGameFromADll()
    {
        using var dir = MakeProject(Source);
        var (pe, pdb) = GameLoader.Compile(dir.File("tiny.csproj"));
        File.WriteAllBytes(dir.File("game.dll"), pe);
        File.WriteAllBytes(dir.File("game.pdb"), pdb);

        var game = GameLoader.Load(dir.File("game.dll")).Game;
        Assert.That(game, Is.InstanceOf<IGame>(), "IGame is shared with the engine, not a second copy");
        Assert.That(game.Name, Is.EqualTo("Tiny 6"));
    }

    [Test]
    public void CompilesWithInMemoryReferencesLikeASingleFileBuild()
    {
        using var dir = MakeProject(Source);
        var (pe, _) = GameLoader.Compile(dir.File("tiny.csproj"), inMemoryReferences: true);
        File.WriteAllBytes(dir.File("game.dll"), pe);
        var game = GameLoader.Load(dir.File("game.dll")).Game;
        Assert.That(game.Name, Is.EqualTo("Tiny 6"));
        Assert.That(game.Icon, Is.EqualTo("icon.png"), "default icon convention");
    }

    [Test]
    public void CompileErrorsAreReported()
    {
        using var dir = MakeProject("public class Broken { int x = ; }");
        var ex = Assert.Throws<GameLoadException>(() => GameLoader.Load(dir.File("tiny.csproj")));
        Assert.That(ex!.Message, Does.Contain("TinyGame.cs"));
    }

    [Test]
    public void MissingIGameIsReported()
    {
        using var dir = MakeProject("public class NotAGame { }");
        Assert.Throws<GameLoadException>(() => GameLoader.Load(dir.File("tiny.csproj")));
    }

    [Test]
    public void MissingFileIsReported() =>
        Assert.Throws<GameLoadException>(() => GameLoader.Load("/definitely/not/here/game.dll"));
}
