namespace Motorwerk;

/// <summary>Built-in systems that every <see cref="Scene"/> runs by default.</summary>
public static class Systems
{
    public static void Move(World w, Frame f)
    {
        foreach (var (e, t, v) in w.Query<Transform, Velocity>())
            w.Set(e, t with { Position = t.Position + v.Value * f.Dt });
    }

    public static void Animate(World w, Frame f)
    {
        foreach (var (e, sprite, anim) in w.Query<Sprite, Animator>())
        {
            if (!sprite.Sheet.Animations.TryGetValue(anim.Current, out var clip) || clip.Frames.Length == 0) continue;
            var time = anim.Time + f.Dt;
            var step = (int)(time / clip.FrameTime);
            var index = clip.Loop ? step % clip.Frames.Length : Math.Min(step, clip.Frames.Length - 1);
            w.Set(e, anim with { Time = time });
            if (sprite.Frame != clip.Frames[index]) w.Set(e, sprite with { Frame = clip.Frames[index] });
        }
    }

    public static void DrawBoxes(World w, IRenderer r)
    {
        foreach (var (_, t, box) in w.Query<Transform, Box>().OrderBy(x => x.B.Layer))
        {
            var rect = new RectF(t.Position, box.Size * t.Scale);
            if (box.Filled) r.FillRect(rect, box.Color);
            else r.StrokeRect(rect, box.Color);
        }
    }

    public static void DrawSprites(World w, IRenderer r)
    {
        foreach (var (_, t, s) in w.Query<Transform, Sprite>().OrderBy(x => x.B.Layer))
        {
            // Wrap frame numbers the sheet doesn't have (e.g. a missing image replaced by the one-frame stand-in).
            if (s.Sheet.Frames.Count == 0) continue;
            var src = s.Sheet.Frames[(s.Frame % s.Sheet.Frames.Count + s.Sheet.Frames.Count) % s.Sheet.Frames.Count];
            r.DrawTexture(s.Sheet.Texture, src, new RectF(t.Position, src.Size * t.Scale), t.Rotation, s.FlipX);
        }
    }

    public static void DrawLabels(World w, IRenderer r)
    {
        foreach (var (_, t, l) in w.Query<Transform, Label>().OrderBy(x => x.B.Layer))
        {
            Icons.DrawText(w, r, l.Value, t.Position, l.Color, l.Size * t.Scale, l.Font);
        }
    }
}
