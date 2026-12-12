using System.Numerics;
using Motorwerk;

namespace tests;

public class InputTests
{
    [Test]
    public void PressedIsTrueOnlyOnTheFirstFrame()
    {
        var input = new InputState();
        input.Keys[(int)Key.Space] = true;
        Assert.That(input.Pressed(Key.Space) && input.Held(Key.Space));
        input.BeginFrame();
        Assert.That(input.Pressed(Key.Space), Is.False);
        Assert.That(input.Held(Key.Space));
        input.Keys[(int)Key.Space] = false;
        Assert.That(input.Released(Key.Space));
    }

    [Test]
    public void PunctuationAndEditingKeysCanBeBound()
    {
        var input = new InputState();
        var actions = new ActionMap(input);
        actions.Bind("rename", "Period", "Key.Slash", "Delete", "PageUp", "LeftBracket");

        input.Keys[(int)Key.Period] = true;
        Assert.That(actions.Held("rename"));
        Assert.That((int)Key.Slash, Is.EqualTo(56), "values are SDL scancodes");
        Assert.That((int)Key.Delete, Is.EqualTo(76));
        Assert.That(actions.BindingsFor("rename", 0).Select(b => b.Label), Is.EqualTo(new[] { "Period", "Slash", "Delete", "PageUp", "LeftBracket" }));
    }

    [Test]
    public void TheMouseWheelCountsForOneFrame()
    {
        var input = new InputState();
        input.MouseWheel = 2;
        Assert.That(input.MouseWheel, Is.EqualTo(2));
        input.BeginFrame();
        Assert.That(input.MouseWheel, Is.Zero);
    }

    [Test]
    public void MoveCombinesKeyboardForPlayerOneAndPads()
    {
        var input = new InputState();
        input.Keys[(int)Key.D] = true;
        input.Keys[(int)Key.S] = true;
        input.Pads[3].Axes[(int)PadAxis.LeftX] = -0.5f;

        Assert.That(input.Move(0).Length(), Is.EqualTo(1).Within(1e-5));
        Assert.That(input.Move(0).X, Is.GreaterThan(0));
        Assert.That(input.Move(3), Is.EqualTo(new Vector2(-0.5f, 0)));
        Assert.That(input.Move(1), Is.EqualTo(Vector2.Zero));
    }

    [Test]
    public void ActionsMapKeysToPlayerZeroAndPadsToTheirPlayer()
    {
        var input = new InputState();
        var actions = new ActionMap(input);
        actions.Bind("jump", "Space", "Pad.South");
        actions.Bind("right", "Pad.LeftX+");

        input.Keys[(int)Key.Space] = true;
        input.Pads[2].Now[(int)PadButton.South] = true;
        input.Pads[5].Axes[(int)PadAxis.LeftX] = 0.9f;

        Assert.That(actions.Pressed("jump", 0));
        Assert.That(actions.Pressed("jump", 2));
        Assert.That(actions.Held("jump", 1), Is.False);
        Assert.That(actions.Held("right", 5));
        Assert.That(actions.Held("missing"), Is.False);

        input.BeginFrame();
        Assert.That(actions.Pressed("jump", 2), Is.False);
        Assert.That(actions.Held("jump", 2));
    }

    [Test]
    public void RebindChangesOnlyThatPlayer()
    {
        var input = new InputState();
        var actions = new ActionMap(input);
        actions.Bind("jump", "Space", "Pad.South");
        actions.Rebind(3, "jump", [new PadBinding(PadButton.North)]);

        input.Pads[3].Now[(int)PadButton.South] = true;
        input.Pads[4].Now[(int)PadButton.South] = true;
        Assert.That(actions.Held("jump", 3), Is.False);
        Assert.That(actions.Held("jump", 4));
        input.Pads[3].Now[(int)PadButton.North] = true;
        Assert.That(actions.Held("jump", 3));
        Assert.That(actions.PressedByAnyone("jump"));

        actions.ResetPlayer(3);
        Assert.That(actions.BindingsFor("jump", 3), Has.Count.EqualTo(2));
    }

    [Test]
    public void ValueAndDirectionUseStickAmounts()
    {
        var input = new InputState();
        var actions = new ActionMap(input);
        actions.Bind("left", "A", "Pad.LeftX-");
        actions.Bind("right", "D", "Pad.LeftX+");
        actions.Bind("up", "W");
        actions.Bind("down", "S");

        input.Pads[2].Axes[(int)PadAxis.LeftX] = -0.4f;
        Assert.That(actions.Value("left", 2), Is.EqualTo(0.4f).Within(1e-5));
        Assert.That(actions.Value("right", 2), Is.Zero);
        Assert.That(actions.Direction(2, "left", "right", "up", "down"), Is.EqualTo(new Vector2(-0.4f, 0)));

        input.Keys[(int)Key.D] = input.Keys[(int)Key.S] = true;
        Assert.That(actions.Direction(0, "left", "right", "up", "down").Length(), Is.EqualTo(1).Within(1e-5));
        Assert.That(actions.Direction(1, "left", "right", "up", "down"), Is.EqualTo(Vector2.Zero), "keys belong to player 0");
    }

    [Test]
    public void CaptureReturnsNewPresses()
    {
        var input = new InputState();
        var actions = new ActionMap(input);
        Assert.That(actions.Capture(0), Is.Null);

        input.Keys[(int)Key.Q] = true;
        Assert.That(actions.Capture(0), Is.EqualTo(new KeyBinding(Key.Q)));
        Assert.That(actions.Capture(1), Is.Null, "only player 0 owns the keyboard");

        input.BeginFrame();
        Assert.That(actions.Capture(0), Is.Null, "held keys are not new presses");
        input.Pads[1].Axes[(int)PadAxis.RightY] = -0.8f;
        Assert.That(actions.Capture(1), Is.EqualTo(new AxisBinding(PadAxis.RightY, -1)));
    }

    [Test]
    public void BindingsExportAndLoadThroughSettings()
    {
        using var dir = new TempDir();
        var actions = new ActionMap(new InputState());
        actions.Bind("jump", "Space");
        actions.Rebind(0, "jump", [new KeyBinding(Key.Q), new PadBinding(PadButton.West)]);
        actions.Rebind(5, "jump", [new AxisBinding(PadAxis.LeftY, -1)]);
        var settings = GameSettings.Load(dir.File("game.settings.json"));
        settings.Set("bindings", actions.Export());
        settings.Save();

        var again = new ActionMap(new InputState());
        again.Bind("jump", "Space");
        var saved = GameSettings.Load(dir.File("game.settings.json")).Get<Dictionary<int, Dictionary<string, string[]>>>("bindings", []);
        saved[2] = new() { ["jump"] = ["Joystick.Fire", "Pad.South"] };
        again.Load(saved);

        Assert.That(again.BindingsFor("jump", 0), Is.EqualTo(actions.BindingsFor("jump", 0)));
        Assert.That(again.BindingsFor("jump", 5), Is.EqualTo(new[] { new AxisBinding(PadAxis.LeftY, -1) }));
        Assert.That(again.BindingsFor("jump", 2), Is.EqualTo(new[] { new PadBinding(PadButton.South) }), "bad entries are skipped");
        Assert.That(again.BindingsFor("jump", 1), Is.EqualTo(new[] { new KeyBinding(Key.Space) }));
    }

    [TestCase("Space", typeof(KeyBinding))]
    [TestCase("Key.escape", typeof(KeyBinding))]
    [TestCase("Pad.South", typeof(PadBinding))]
    [TestCase("Pad.LeftY-", typeof(AxisBinding))]
    [TestCase("Mouse.Left", typeof(MouseBinding))]
    public void BindingsParse(string text, Type expected) => Assert.That(Binding.Parse(text), Is.InstanceOf(expected));

    [TestCase("Key.W", "W")]
    [TestCase("Pad.South", "Pad A")]
    [TestCase("Pad.DPadLeft", "D-pad Left")]
    [TestCase("Pad.LeftX-", "L-stick Left")]
    [TestCase("Pad.RightY+", "R-stick Down")]
    [TestCase("Pad.LeftTrigger+", "LT")]
    public void BindingsHaveMenuLabelsAndRoundTrip(string text, string label)
    {
        var binding = Binding.Parse(text);
        Assert.That(binding.Label, Is.EqualTo(label));
        Assert.That(Binding.Parse(binding.ToString()), Is.EqualTo(binding));
    }

    [Test]
    public void BadBindingsThrow() => Assert.Throws<FormatException>(() => Binding.Parse("Joystick.Fire"));
}
