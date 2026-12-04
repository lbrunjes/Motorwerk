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
}
