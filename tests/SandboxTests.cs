using Motorwerk;

namespace tests;

public class SandboxTests
{
    static List<string> Check(string body, string extraTypes = "", bool unsafeCode = false)
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("g.csproj"), $"<Project><PropertyGroup><AssemblyName>g</AssemblyName><ImplicitUsings>enable</ImplicitUsings>"
            + $"<AllowUnsafeBlocks>{unsafeCode.ToString().ToLowerInvariant()}</AllowUnsafeBlocks></PropertyGroup></Project>");
        File.WriteAllText(dir.File("G.cs"), $$"""
            using Motorwerk;
            public class G : IGame
            {
                public string Name => "g";
                public void Init(Engine engine) { {{body}} }
            }
            {{extraTypes}}
            """);
        return Sandbox.Check(GameLoader.Compile(dir.File("g.csproj")).Pe, dir.Path);
    }

    [Test]
    public void OrdinaryGameCodeIsAllowed() => Assert.That(Check("""
        var names = new List<string> { "a", "b" };
        var dict = names.ToDictionary(n => n, n => n.Length);
        var text = $"{names.Count} {string.Join(", ", names, "c", "d")} {Math.Sqrt(2):F2} {new System.Numerics.Vector2(1, 2)}";
        int[] numbers = [1, 2, 3];
        ReadOnlySpan<int> span = [4, 5, 6];
        List<int> list = [.. numbers, .. span];
        var sb = new System.Text.StringBuilder().Append(text);
        var task = System.Threading.Tasks.Task.Run(async () => { await System.Threading.Tasks.Task.Delay(1); return 1; });
        engine.Log.Info(sb.ToString() + Random.Shared.Next() + dict.Count + list.Sum() + typeof(G).Name);
        engine.Settings.Set("x", 1);
        engine.Saves.Save("slot", list);
        foreach (var n in Gen()) engine.Log.Info(n.ToString());
        IEnumerable<int> Gen() { yield return 1; }
        """), Is.Empty);

    [TestCase("System.IO.File.ReadAllText(\"/etc/passwd\");", "System.IO.File")]
    [TestCase("new System.Net.Http.HttpClient().Dispose();", "System.Net.Http.HttpClient")]
    [TestCase("System.Diagnostics.Process.Start(\"ls\");", "System.Diagnostics.Process")]
    [TestCase("typeof(G).Assembly.GetTypes();", "System.Reflection.Assembly")]
    [TestCase("Type.GetType(\"System.IO.File\")!.InvokeMember(\"Delete\", 0, null, null, null);", "System.Type.InvokeMember")]
    [TestCase("Activator.CreateInstance(typeof(G));", "System.Activator")]
    [TestCase("Environment.Exit(0);", "System.Environment")]
    [TestCase("System.Linq.Expressions.Expression.Constant(1);", "System.Linq.Expressions.Expression")]
    [TestCase("GameSettings.Load(\"/tmp/evil.json\");", "Motorwerk.GameSettings.Load")]
    [TestCase("new Font(\"/etc/passwd\");", "Motorwerk.Font..ctor")]
    [TestCase("engine.Renderer.LoadTexture(new byte[1], \"x\");", "Motorwerk.IRenderer.LoadTexture")]
    [TestCase("var hasHero = engine.Assets.Exists(\"hero.png\") ? 1 : 0;", "")]
    [TestCase("var list = new List<System.IO.FileInfo>();", "System.IO.FileInfo")]
    [TestCase("System.Runtime.CompilerServices.Unsafe.As<string>(new object());", "System.Runtime.CompilerServices.Unsafe")]
    public void OutsideAccessIsReported(string code, string expected) =>
        Assert.That(Check(code), expected.Length == 0 ? Is.Empty : Does.Contain(expected));

    [Test]
    public void GenericArgumentsAreChecked() =>
        Assert.That(Check("", """
            public static class Maker { public static T Make<T>() where T : new() => new T(); }
            public static class Use { public static object Go() => Maker.Make<System.Net.Http.HttpClient>(); }
            """), Does.Contain("System.Net.Http.HttpClient"));

    [Test]
    public void NativeAndUnsafeCodeIsReported()
    {
        Assert.That(Check("", """
            static class Native { [System.Runtime.InteropServices.DllImport("libc")] public static extern int getpid(); }
            """), Has.Some.StartsWith("native code"));
        Assert.That(Check("", "static unsafe class Raw { public static int Read(int* p) => *p; }", unsafeCode: true), Does.Contain("unsafe code"));
    }

    [Test]
    public void TheDemoIsSandboxed()
    {
        var demo = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../motorwerk.host/bin/Debug/net10.0/game.dll");
        if (!File.Exists(demo)) Assert.Ignore("build the demo first");
        Assert.That(Sandbox.Check(demo), Is.Empty);
    }

    [Test]
    public void AssetPathsCantLeaveTheAssetsFolder()
    {
        using var dir = new TempDir();
        Directory.CreateDirectory(dir.File("assets"));
        File.WriteAllText(dir.File("secret.txt"), "hidden");
        File.WriteAllText(dir.File("assets/ok.txt"), "fine");
        using var assets = new Assets(dir.File("assets"), null, new FakeRenderer());
        Assert.That(assets.Text("ok.txt"), Is.EqualTo("fine"));
        Assert.Throws<UnauthorizedAccessException>(() => assets.Text("../secret.txt"));
        Assert.Throws<UnauthorizedAccessException>(() => assets.Text(dir.File("secret.txt")));
    }
}
