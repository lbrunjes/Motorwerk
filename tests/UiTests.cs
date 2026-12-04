using System.Numerics;
using Motorwerk;

namespace tests;

public class UiTests
{
    [Test]
    public void ClickingAButtonRunsIt()
    {
        using var dir = new TempDir();
        var engine = TestEngine.Create(dir);
        var w = new World();
        var clicks = 0;
        w.Create(new Transform(new(100, 100)), new Button("Go", new(50, 20), _ => clicks++));

        engine.Input.MousePosition = new(120, 110);
        engine.Input.Mouse[(int)MouseButton.Left] = true;
        Ui.Update(w, new Frame(engine, 0, 0));
        Assert.That(clicks, Is.EqualTo(1));

        engine.Input.BeginFrame();
        Ui.Update(w, new Frame(engine, 0, 0));
        Assert.That(clicks, Is.EqualTo(1), "holding the mouse doesn't click again");
    }

    [Test]
    public void KeyboardMovesFocusAndTypesIntoTextInputs()
    {
        using var dir = new TempDir();
        var engine = TestEngine.Create(dir);
        var input = engine.Input;
        var w = new World();
        var box = w.Create(new Transform(new(0, 0)), new TextInput("", new Vector2(100, 20), MaxLength: 5));
        var pressed = false;
        var button = w.Create(new Transform(new(0, 50)), new Button("OK", new(100, 20), _ => pressed = true));

        input.Keys[(int)Key.Tab] = true;
        Ui.Update(w, new Frame(engine, 0, 0));
        Assert.That(w.Res<UiState>().Focused, Is.EqualTo(box));

        input.BeginFrame();
        input.TypedText = "Hello world";
        Ui.Update(w, new Frame(engine, 0, 0));
        Assert.That(w.Get<TextInput>(box).Value, Is.EqualTo("Hello"));

        input.BeginFrame();
        input.KeyEventList.AddRange([Key.Backspace, Key.Backspace]);
        Ui.Update(w, new Frame(engine, 0, 0));
        Assert.That(w.Get<TextInput>(box).Value, Is.EqualTo("Hel"));

        input.BeginFrame();
        input.Keys[(int)Key.Tab] = false;
        input.Pads[6].Now[(int)PadButton.DPadDown] = true;
        Ui.Update(w, new Frame(engine, 0, 0));
        Assert.That(w.Res<UiState>().Focused, Is.EqualTo(button));

        input.BeginFrame();
        input.Keys[(int)Key.Return] = true;
        Ui.Update(w, new Frame(engine, 0, 0));
        Assert.That(pressed);
    }

    [Test]
    public void DrawShowsPlaceholderAndLabels()
    {
        var renderer = new FakeRenderer();
        var w = new World();
        w.Create(new Transform(new(0, 0)), new TextInput("", new Vector2(100, 20), "Name?"));
        w.Create(new Transform(new(0, 40)), new Button("Play", new(100, 20)));
        Ui.Draw(w, renderer);
        Assert.That(renderer.Calls, Has.Some.EqualTo("text Name?").And.Some.EqualTo("text Play"));
    }

    static void Step(Engine engine, World w, Action<InputState> input)
    {
        engine.Input.BeginFrame();
        Array.Clear(engine.Input.Keys);
        input(engine.Input);
        Ui.Update(w, new Frame(engine, 0, 0));
    }

    [Test]
    public void CheckboxesToggleByClickOrConfirm()
    {
        using var dir = new TempDir();
        var engine = TestEngine.Create(dir);
        var w = new World();
        var changes = new List<bool>();
        var box = w.Create(new Transform(new(0, 0)), new Checkbox("Trees", new(200, 40), OnChange: (_, on) => changes.Add(on)));

        Step(engine, w, i => (i.MousePosition, i.Mouse[(int)MouseButton.Left]) = (new(10, 10), true));
        Assert.That(w.Get<Checkbox>(box).Checked);
        Step(engine, w, i => i.Mouse[(int)MouseButton.Left] = false);
        Step(engine, w, i => i.Keys[(int)Key.Return] = true);
        Assert.That(w.Get<Checkbox>(box).Checked, Is.False);
        Assert.That(changes, Is.EqualTo(new[] { true, false }));
    }

    [Test]
    public void SlidersDragAndNudgeAndSnap()
    {
        using var dir = new TempDir();
        var engine = TestEngine.Create(dir);
        var w = new World();
        var values = new List<float>();
        var slider = w.Create(new Transform(new(100, 0)), new Slider(50, new(200, 40), 0, 100, 10, "Volume", (_, v) => values.Add(v)));

        Step(engine, w, i => (i.MousePosition, i.Mouse[(int)MouseButton.Left]) = (new(166, 20), true)); // 33% along
        Assert.That(w.Get<Slider>(slider).Value, Is.EqualTo(30), "snaps to the nearest step of 10");
        Step(engine, w, i => (i.MousePosition, i.Mouse[(int)MouseButton.Left]) = (new(500, 20), true)); // dragged past the end
        Assert.That(w.Get<Slider>(slider).Value, Is.EqualTo(100));
        Step(engine, w, i => i.Mouse[(int)MouseButton.Left] = false);
        Step(engine, w, i => (i.MousePosition, i.Keys[(int)Key.Left]) = (new(150, 20), true)); // released: moving the mouse doesn't drag
        Assert.That(w.Get<Slider>(slider).Value, Is.EqualTo(90), "ui_left nudges one step");
        Step(engine, w, i => i.Pads[3].Now[(int)PadButton.DPadRight] = true);
        Assert.That(w.Get<Slider>(slider).Value, Is.EqualTo(100));
        Assert.That(values.Last(), Is.EqualTo(100));
    }

    [Test]
    public void DropdownsOpenPickAndCancel()
    {
        using var dir = new TempDir();
        var engine = TestEngine.Create(dir);
        var w = new World();
        var picks = new List<int>();
        var list = w.Create(new Transform(new(0, 0)), new Dropdown(["Easy", "Normal", "Hard"], new(200, 40), 1, (_, i) => picks.Add(i)));
        var below = 0;
        w.Create(new Transform(new(0, 60)), new Button("Under the list", new(200, 40), _ => below++));
        w.Res<UiState>().Focused = list;

        Step(engine, w, i => i.Keys[(int)Key.Return] = true);
        Assert.That(w.Get<Dropdown>(list).Open);
        Step(engine, w, i => i.Keys[(int)Key.Down] = true);
        Assert.That(w.Get<Dropdown>(list).Highlight, Is.EqualTo(2));
        Assert.That(w.Res<UiState>().Focused, Is.EqualTo(list), "an open list keeps ui_down for itself");
        Step(engine, w, i => i.Keys[(int)Key.Return] = true);
        Assert.That(w.Get<Dropdown>(list) is { Open: false, Selected: 2, SelectedText: "Hard" });

        // Open with the mouse, click the first option (over the button underneath, which mustn't fire).
        Step(engine, w, i => (i.MousePosition, i.Mouse[(int)MouseButton.Left]) = (new(10, 10), true));
        Step(engine, w, i => (i.MousePosition, i.Mouse[(int)MouseButton.Left]) = (new(10, 50), false));
        Step(engine, w, i => (i.MousePosition, i.Mouse[(int)MouseButton.Left]) = (new(10, 50), true));
        Assert.That(w.Get<Dropdown>(list) is { Open: false, Selected: 0 });
        Assert.That(below, Is.Zero);

        Step(engine, w, i => i.Mouse[(int)MouseButton.Left] = false);
        Step(engine, w, i => i.Keys[(int)Key.Return] = true);
        Step(engine, w, i => i.Keys[(int)Key.Escape] = true);
        Assert.That(w.Get<Dropdown>(list) is { Open: false, Selected: 0 }, "ui_cancel closes without changing");
        Assert.That(w.Res<UiState>().ListOpen, "the frame it closed still counts, so Escape isn't also 'back'");
        Assert.That(picks, Is.EqualTo(new[] { 2, 0 }));
    }

    [Test]
    public void NewControlsDraw()
    {
        var renderer = new FakeRenderer();
        var w = new World();
        w.Create(new Transform(new(0, 0)), new Checkbox("Trees", new(200, 40), true));
        w.Create(new Transform(new(0, 50)), new Slider(0.5f, new(200, 40), Label: "Volume"));
        w.Create(new Transform(new(0, 100)), new Dropdown(["Easy", "Hard"], new(200, 40)) { Open = true });
        Ui.Draw(w, renderer);
        Assert.That(renderer.Calls, Has.Some.EqualTo("text Trees").And.Some.EqualTo("text Volume: 0.5")
            .And.Some.EqualTo("text Easy").And.Some.EqualTo("text Hard").And.Some.EqualTo("text ▲"));
    }
}
