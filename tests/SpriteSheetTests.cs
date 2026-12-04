using Motorwerk;

namespace tests;

public class SpriteSheetTests
{
    static readonly Texture Tex = new(1, 64, 32);

    [Test]
    public void GridCutsRowsThenColumns()
    {
        var sheet = SpriteSheet.Grid(Tex, 16, 16, new Animation("walk", [0, 1]));
        Assert.That(sheet.Frames, Has.Count.EqualTo(8));
        Assert.That(sheet.Frames[5], Is.EqualTo(new RectF(16, 16, 16, 16)));
        Assert.That(sheet.Animations["walk"].Frames, Is.EqualTo(new[] { 0, 1 }));
    }

    [Test]
    public void ZeroCellIsTheWholeImage()
    {
        var sheet = SpriteSheet.Parse(Tex, """{ "cell": [0, 0], "animations": { "idle": { "frames": [0] } } }""");
        Assert.That(sheet.Frames, Is.EqualTo(new[] { new RectF(0, 0, 64, 32) }));
        Assert.That(sheet.Animations, Contains.Key("idle"));
    }

    [Test]
    public void ParsesAsepriteArrayWithTags()
    {
        var json = """
        {
          "frames": [
            { "frame": { "x": 0, "y": 0, "w": 16, "h": 16 }, "duration": 100 },
            { "frame": { "x": 16, "y": 0, "w": 16, "h": 16 }, "duration": 300 },
            { "frame": { "x": 32, "y": 0, "w": 16, "h": 16 }, "duration": 50 }
          ],
          "meta": { "frameTags": [ { "name": "run", "from": 0, "to": 1 } ] }
        }
        """;
        var sheet = SpriteSheet.Parse(Tex, json);
        Assert.That(sheet.Frames, Has.Count.EqualTo(3));
        Assert.That(sheet.Frames[2].X, Is.EqualTo(32));
        Assert.That(sheet.Animations["run"].Frames, Is.EqualTo(new[] { 0, 1 }));
        Assert.That(sheet.Animations["run"].FrameTime, Is.EqualTo(0.2f).Within(1e-5));
    }

    [Test]
    public void ParsesTexturePackerObjectFrames()
    {
        var json = """{ "frames": { "a.png": { "frame": {"x":1,"y":2,"w":3,"h":4} }, "b.png": { "frame": {"x":5,"y":6,"w":7,"h":8} } } }""";
        var sheet = SpriteSheet.Parse(Tex, json);
        Assert.That(sheet.Frames, Is.EqualTo(new[] { new RectF(1, 2, 3, 4), new RectF(5, 6, 7, 8) }));
    }

    [Test]
    public void ParsesSimpleGridForm()
    {
        var json = """
        // comments are fine
        { "cell": [32, 32], "animations": { "spin": { "frames": [1, 0], "frameTime": 0.5, "loop": false } } }
        """;
        var sheet = SpriteSheet.Parse(Tex, json);
        Assert.That(sheet.Frames, Has.Count.EqualTo(2));
        Assert.That(sheet.Animations["spin"], Has.Property("Loop").False.And.Property("FrameTime").EqualTo(0.5f));
    }

    [Test]
    public void AnimateSystemStepsAndLoops()
    {
        using var dir = new TempDir();
        var engine = TestEngine.Create(dir);
        var w = new World();
        var sheet = SpriteSheet.Grid(Tex, 16, 16, new Animation("walk", [4, 5, 6], 0.1f));
        var e = w.Create(new Sprite(sheet), new Animator("walk"));

        var frames = Enumerable.Range(0, 4).Select(_ =>
        {
            Systems.Animate(w, new Frame(engine, 0.1001f, 0));
            return w.Get<Sprite>(e).Frame;
        });
        Assert.That(frames, Is.EqualTo(new[] { 5, 6, 4, 5 }));
    }
}
