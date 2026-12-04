using System.Text.Json;

namespace Motorwerk;

public sealed record Animation(string Name, int[] Frames, float FrameTime = 0.15f, bool Loop = true);

public sealed record SpriteSheet(Texture Texture, IReadOnlyList<RectF> Frames, IReadOnlyDictionary<string, Animation> Animations)
{
    public static SpriteSheet Grid(Texture texture, int cellWidth, int cellHeight, params Animation[] animations)
    {
        var (cols, rows) = (texture.Width / cellWidth, texture.Height / cellHeight);
        RectF[] frames = [.. from r in Enumerable.Range(0, rows)
                             from c in Enumerable.Range(0, cols)
                             select new RectF(c * cellWidth, r * cellHeight, cellWidth, cellHeight)];
        return new(texture, frames, animations.ToDictionary(a => a.Name));
    }

    /// <summary>
    /// Reads sprite sheet JSON. Supports the Aseprite / TexturePacker layout
    /// ({"frames": [ {"frame": {x,y,w,h}, "duration": ms} ], "meta": {"frameTags": [{name, from, to}]}})
    /// with "frames" as an array or an object, plus a hand-writable grid form
    /// ({"cell": [16, 16], "animations": {"walk": {"frames": [0,1,2], "frameTime": 0.1, "loop": true}}}).
    /// </summary>
    public static SpriteSheet Parse(Texture texture, string json)
    {
        using var doc = JsonDocument.Parse(json, new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var root = doc.RootElement;
        var frames = new List<RectF>();
        var durations = new List<float>();

        // "cell": [0, 0] means one frame covering the whole image.
        if (root.TryGetProperty("cell", out var cell))
        {
            var (w, h) = (cell[0].GetInt32(), cell[1].GetInt32());
            frames.AddRange(Grid(texture, w > 0 ? w : texture.Width, h > 0 ? h : texture.Height).Frames);
        }
        if (root.TryGetProperty("frames", out var list))
        {
            var items = list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : list.EnumerateObject().Select(p => p.Value);
            foreach (var item in items)
            {
                var f = item.GetProperty("frame");
                frames.Add(new(f.GetProperty("x").GetSingle(), f.GetProperty("y").GetSingle(), f.GetProperty("w").GetSingle(), f.GetProperty("h").GetSingle()));
                durations.Add(item.TryGetProperty("duration", out var d) ? d.GetSingle() / 1000f : 0.1f);
            }
        }

        var animations = new Dictionary<string, Animation>();
        if (root.TryGetProperty("meta", out var meta) && meta.TryGetProperty("frameTags", out var tags))
        {
            foreach (var tag in tags.EnumerateArray())
            {
                var (from, to) = (tag.GetProperty("from").GetInt32(), tag.GetProperty("to").GetInt32());
                var name = tag.GetProperty("name").GetString()!;
                animations[name] = new(name, [.. Enumerable.Range(from, to - from + 1)], durations.Skip(from).Take(to - from + 1).DefaultIfEmpty(0.1f).Average());
            }
        }

        if (root.TryGetProperty("animations", out var anims))
        {
            foreach (var a in anims.EnumerateObject())
            {
                animations[a.Name] = new(a.Name,
                    [.. a.Value.GetProperty("frames").EnumerateArray().Select(x => x.GetInt32())],
                    a.Value.TryGetProperty("frameTime", out var ft) ? ft.GetSingle() : 0.15f,
                    !a.Value.TryGetProperty("loop", out var loop) || loop.GetBoolean());
            }
        }

        return new(texture, frames, animations);
    }
}
