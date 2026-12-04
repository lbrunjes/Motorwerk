using Motorwerk;

namespace tests;

public class SceneTests
{
    sealed class LogScene(List<string> log, string name) : Scene(defaults: false)
    {
        public override void Enter(Engine engine)
        {
            log.Add($"enter {name}");
            Updates.Add((w, f) => log.Add($"update {name}"));
        }
        public override void Exit(Engine engine) => log.Add($"exit {name}");
    }

    [Test]
    public void SwitchPushAndPopAreAppliedBetweenUpdates()
    {
        using var dir = new TempDir();
        var engine = TestEngine.Create(dir);
        var log = new List<string>();
        engine.Scenes.Register("a", () => new LogScene(log, "a"));
        engine.Scenes.Register("b", () => new LogScene(log, "b"));

        engine.Scenes.Switch("a");
        engine.Update(0.1f);
        engine.Scenes.Push("b");
        engine.Update(0.1f);
        engine.Scenes.Pop();
        engine.Update(0.1f);
        engine.Scenes.Switch("b");
        engine.Update(0.1f);

        Assert.That(log, Is.EqualTo(new[]
        {
            "enter a", "update a",
            "enter b", "update b",
            "exit b", "update a",
            "exit a", "enter b", "update b",
        }));
    }

    [Test]
    public void UnknownSceneGivesAHelpfulError()
    {
        using var dir = new TempDir();
        var engine = TestEngine.Create(dir);
        engine.Scenes.Switch("nope");
        var ex = Assert.Throws<KeyNotFoundException>(() => engine.Update(0));
        Assert.That(ex!.Message, Does.Contain("Scenes.Register"));
    }

    [Test]
    public void DrawRendersEveryScene()
    {
        using var dir = new TempDir();
        var renderer = new FakeRenderer();
        var engine = TestEngine.Create(dir, renderer);
        engine.Scenes.Register("s", () => new Scene { Background = Color.Blue });
        engine.Scenes.Switch("s");
        engine.Update(0);
        engine.Scenes.Current!.World.Create(new Transform(new(1, 2)), new Box(new(3, 4), Color.Red));
        engine.Draw();
        Assert.That(renderer.Calls, Is.EqualTo(new[] { $"clear {Color.Blue}", $"fill {new RectF(1, 2, 3, 4)}" }));
    }
}
