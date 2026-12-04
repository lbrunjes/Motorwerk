namespace Motorwerk;

/// <summary>Loads and caches game files from the game's assets folder.</summary>
public sealed class Assets(string root, IRenderer renderer, IAudio? audio = null)
{
    readonly Dictionary<string, object> cache = [];
    readonly IAudio audio = audio ?? new NullAudio();

    public string Root => root;

    /// <summary>Turns a path relative to the assets folder into a full path, checking it exists.</summary>
    public string Resolve(string path)
    {
        var full = Path.GetFullPath(path, root);
        return File.Exists(full) ? full : throw new FileNotFoundException($"Asset not found: {full}", full);
    }

    public Texture Texture(string path) => Cached(path, () => renderer.LoadTexture(Resolve(path)));

    public Font Font(string path) => Cached(path, () => new Font(Resolve(path)));

    /// <summary>A sound effect (.wav). Play it with <c>engine.Audio.Play(sound)</c>.</summary>
    public Sound Sound(string path) => Cached(path, () => audio.Load(Resolve(path)));

    public string Text(string path) => File.ReadAllText(Resolve(path));

    /// <summary>A sprite sheet cut into equal cells, read left-to-right, top-to-bottom.</summary>
    public SpriteSheet Sheet(string image, int cellWidth, int cellHeight, params Animation[] animations) =>
        Cached($"{image}#{cellWidth}x{cellHeight}", () => SpriteSheet.Grid(Texture(image), cellWidth, cellHeight, animations));

    /// <summary>A sprite sheet described by a JSON file (Aseprite, TexturePacker or simple frame list).</summary>
    public SpriteSheet Sheet(string image, string json) =>
        Cached($"{image}#{json}", () => SpriteSheet.Parse(Texture(image), Text(json)));

    T Cached<T>(string key, Func<T> load) where T : notnull
    {
        var k = $"{typeof(T).Name}:{key}";
        if (!cache.TryGetValue(k, out var value)) cache[k] = value = load();
        return (T)value;
    }
}
