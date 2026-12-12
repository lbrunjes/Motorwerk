using System.Numerics;
using Motorwerk;

namespace tests;

public class IconTests
{
    /// <summary>An engine whose textures are the size of the real button sheet (7 x 4 cells of 64px), with controllers plugged in for players 1 and 2 unless <paramref name="pads"/> is false.</summary>
    static (Engine Engine, FakeRenderer Renderer) Create(TempDir dir, bool pads = true)
    {
        var renderer = new FakeRenderer { TextureSize = (7 * 64, 4 * 64) };
        var engine = TestEngine.Create(dir, renderer);
        engine.Input.Pads[0].Connected = pads;
        engine.Input.Pads[1].Connected = pads;
        engine.Actions.Bind("jump", "Space", "Pad.South");
        engine.Actions.Bind("type", "T");
        return (engine, renderer);
    }

    /// <summary>Shows a scene with the given entities, draws one frame and returns the draw calls.</summary>
    static List<string> DrawScene(Engine engine, FakeRenderer renderer, params object[][] entities)
    {
        var scene = new Scene();
        foreach (var components in entities)
        {
            scene.World.Create(components);
        }
        engine.Scenes.Register("test", () => scene);
        engine.Scenes.Switch("test");
        engine.Update(0);
        renderer.Calls.Clear();
        engine.Draw();
        return renderer.Calls;
    }

    static string Cell(int frame) => $"{new RectF(frame % 7 * 64, frame / 7 * 64, 64, 64)}";

    [Test]
    public void EveryControllerBindingHasItsOwnFrame()
    {
        Assert.That(Icons.FrameOf(Binding.Parse("Pad.South")), Is.EqualTo(0));
        Assert.That(Icons.FrameOf(Binding.Parse("Pad.Start")), Is.EqualTo(6));
        Assert.That(Icons.FrameOf(Binding.Parse("Pad.DPadRight")), Is.EqualTo(14));
        Assert.That(Icons.FrameOf(Binding.Parse("Pad.LeftX-")), Is.EqualTo(15));
        Assert.That(Icons.FrameOf(Binding.Parse("Pad.LeftY+")), Is.EqualTo(18));
        Assert.That(Icons.FrameOf(Binding.Parse("Pad.RightY+")), Is.EqualTo(22));
        Assert.That(Icons.FrameOf(Binding.Parse("Pad.LeftTrigger+")), Is.EqualTo(23));
        Assert.That(Icons.FrameOf(Binding.Parse("Pad.RightTrigger+")), Is.EqualTo(24));
        Assert.That(Icons.FrameOf(Binding.Parse("Space")), Is.Null);
        Assert.That(Icons.FrameOf(Binding.Parse("Mouse.Left")), Is.Null);

        var frames = Enum.GetValues<PadButton>().Select(b => Icons.FrameOf(new PadBinding(b)))
            .Concat(Enum.GetValues<PadAxis>().SelectMany(a => new[] { Icons.FrameOf(new AxisBinding(a, -1)), Icons.FrameOf(new AxisBinding(a, 1)) }))
            .Distinct();
        Assert.That(frames.Count(), Is.EqualTo(25), "triggers share one icon for either sign; everything else is distinct");
    }

    [Test]
    public void LabelTokensDrawTheBoundButton()
    {
        using var dir = new TempDir();
        var (engine, renderer) = Create(dir);

        var calls = DrawScene(engine, renderer, [new Transform(new(100, 50)), new Label("Press {jump} now", Color.White, 20)]);

        // "Press " is 60px wide in the fake renderer, and the icon is 1.4 lines (28px), centred on the 20px line.
        Assert.That(calls, Is.EqualTo(new[]
        {
            $"clear {Color.Black}",
            "text Press ",
            $"texture {Cell(0)} -> {new RectF(160, 46, 28, 28)}",
            "text  now",
        }));
        Assert.That(Icons.MeasureText(engine, "Press {jump} now", 20), Is.EqualTo(new Vector2(60 + 28 + 40, 20)));
    }

    [Test]
    public void TokensFollowRebindingAndNameButtonsDirectly()
    {
        using var dir = new TempDir();
        var (engine, renderer) = Create(dir);
        engine.Actions.Rebind(0, "jump", [Binding.Parse("Space"), Binding.Parse("Pad.RightShoulder")]);

        var calls = DrawScene(engine, renderer,
            [new Transform(new(0, 0)), new Label("{jump}", Color.White, 20)],
            [new Transform(new(0, 100)), new Label("{Pad.LeftTrigger+}{Pad.DPad}", Color.White, 20)]);

        Assert.That(calls, Does.Contain($"texture {Cell(10)} -> {new RectF(0, -4, 28, 28)}"));
        Assert.That(calls, Does.Contain($"texture {Cell(23)} -> {new RectF(0, 96, 28, 28)}"));
        Assert.That(calls, Does.Contain($"texture {Cell(25)} -> {new RectF(28, 96, 28, 28)}"));
    }

    [Test]
    public void OtherBracesStayAsWritten()
    {
        using var dir = new TempDir();
        var (engine, renderer) = Create(dir);

        var calls = DrawScene(engine, renderer,
            [new Transform(new(0, 0)), new Label("{*} {Pad.Nope} {score", Color.White, 20)],
            [new Transform(new(0, 50)), new Label("Type {type}", Color.White, 20)]);

        Assert.That(calls.Count(c => c.StartsWith("texture")), Is.Zero);
        Assert.That(string.Concat(calls.Where(c => c.StartsWith("text ")).Select(c => c[5..])),
            Is.EqualTo("{*} {Pad.Nope} {scoreType [T]"), "an action without a pad binding shows its key's name");
    }

    [Test]
    public void IconComponentShowsThePlayersButton()
    {
        using var dir = new TempDir();
        var (engine, renderer) = Create(dir);
        engine.Actions.Rebind(1, "jump", [Binding.Parse("Pad.North")]);

        var calls = DrawScene(engine, renderer,
            [new Transform(new(10, 10)), new Icon("jump")],
            [new Transform(new(50, 10)) { Scale = 2 }, new Icon("jump", Player: 1, Size: 24)],
            [new Transform(new(100, 10)), new Icon("type")]);

        Assert.That(calls, Is.EqualTo(new[]
        {
            $"clear {Color.Black}",
            $"texture {Cell(0)} -> {new RectF(10, 10, 32, 32)}",
            $"texture {Cell(3)} -> {new RectF(50, 10, 48, 48)}",
            "text [T]",
        }));
    }

    [Test]
    public void WithoutAControllerActionsShowTheirKeys()
    {
        using var dir = new TempDir();
        var (engine, renderer) = Create(dir, pads: false);
        engine.Actions.Bind("fire", "Pad.RightTrigger+", "Mouse.Left");

        var calls = DrawScene(engine, renderer,
            [new Transform(new(0, 0)), new Label("{jump} Jump  {fire} Fire  {Pad.South}", Color.White, 20)],
            [new Transform(new(0, 100)), new Icon("jump")]);

        Assert.That(string.Concat(calls.Where(c => c.StartsWith("text ")).Select(c => c[5..])),
            Is.EqualTo("[Space] Jump  [Mouse Left] Fire  [Space]"), "keys in brackets, the pad binding skipped for the keyboard one");
        Assert.That(calls.Count(c => c.StartsWith("texture")), Is.EqualTo(1), "only a button named outright still draws as a button");

        engine.Input.Pads[0].Connected = true;
        Assert.That(DrawScene(engine, renderer, [new Transform(new(0, 0)), new Label("{jump}", Color.White, 20)]),
            Does.Contain($"texture {Cell(0)} -> {new RectF(0, -4, 28, 28)}"), "plugging a controller in brings the buttons back");
    }

    [Test]
    public void ButtonTextCanHoldIcons()
    {
        using var dir = new TempDir();
        var (engine, renderer) = Create(dir);

        var calls = DrawScene(engine, renderer, [new Transform(new(0, 0)), new Button("{jump} Jump", new(200, 40))]);

        Assert.That(calls.Count(c => c.StartsWith($"texture {Cell(0)}")), Is.EqualTo(1));
        Assert.That(calls, Does.Contain("text  Jump"));
    }
}
