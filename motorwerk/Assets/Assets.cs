using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Motorwerk;

/// <summary>
/// Loads and caches a game's files. A path like "hero.png" is looked up in order:
/// <list type="number">
/// <item>the game's zip (game.dll → game.zip beside it), entry assets/hero.png;</item>
/// <item>the game's assets/ folder beside the dll or .csproj (handy while making the game);</item>
/// <item>the engine's assets/ folder beside Motorwerk (shared assets any game can use);</item>
/// <item>the engine's default for that kind of asset (a checker image, a blip, the built-in font...),
/// with a warning in the log, so a missing file shows up instead of crashing the game.</item>
/// </list>
/// Paths can't leave those folders ("../" and absolute paths are refused).
/// </summary>
public sealed class Assets : IDisposable
{
    readonly Dictionary<string, object> cache = [];
    readonly IRenderer renderer;
    readonly IAudio audio;
    readonly ZipArchive? zip;
    readonly string gameFolder, engineFolder;

    /// <param name="gameFolder">The game's loose assets/ folder.</param>
    /// <param name="zipPath">The game's asset zip (it holds an assets/ folder). Ignored if it doesn't exist.</param>
    /// <param name="engineFolder">The engine's assets/ folder; defaults to assets/ beside Motorwerk.</param>
    public Assets(string gameFolder, string? zipPath, IRenderer renderer, IAudio? audio = null, string? engineFolder = null)
    {
        (this.gameFolder, this.renderer, this.audio) = (Path.GetFullPath(gameFolder), renderer, audio ?? new NullAudio());
        this.engineFolder = Path.GetFullPath(engineFolder ?? Path.Combine(AppContext.BaseDirectory, "assets"));
        if (zipPath is not null && File.Exists(zipPath)) zip = ZipFile.OpenRead(zipPath);
    }

    /// <summary>The game's README.md (from the root of its zip, else beside the game), or "" if it has none.</summary>
    public string Readme => GameFile("README.md") is { } bytes ? Encoding.UTF8.GetString(bytes) : "";

    /// <summary>A file from the root of the game's zip (README.md, config.json), else from beside the game.</summary>
    internal byte[]? GameFile(string name)
    {
        if (zip?.GetEntry(name) is { } entry)
        {
            using var stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
        var loose = Path.Combine(Path.GetDirectoryName(gameFolder)!, name);
        return File.Exists(loose) ? File.ReadAllBytes(loose) : null;
    }

    /// <summary>True if the game's zip, its assets folder or the engine's assets folder has this file.</summary>
    public bool Exists(string path) => Find(path) is not null;

    public Texture Texture(string path) =>
        Cached(path, () => renderer.LoadTexture(Load(path, "defaults/missing.png"), path));

    /// <summary>A TrueType font. If it's missing the built-in font is used.</summary>
    public Font Font(string path) => Cached(path, () =>
    {
        if (Find(path) is { } bytes) return new Font(path, bytes);
        Log.Warn($"Font not found, using the built-in font: {path}");
        return Motorwerk.Font.BuiltIn;
    });

    /// <summary>A sound effect (.wav). Play it with <c>engine.Audio.Play(sound)</c>.</summary>
    public Sound Sound(string path) => Cached(path, () => audio.Load(Load(path, "defaults/missing.wav"), path));

    public string Text(string path) => Encoding.UTF8.GetString(Load(path, "defaults/missing.txt"));

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        IncludeFields = true,
    };

    /// <summary>
    /// A JSON file read into a record or class: game data tables, a prebaked level or world.
    /// Names match case-insensitively and comments are allowed. Returns null (with a warning) if the file is
    /// missing or isn't valid JSON for T.
    /// </summary>
    public T? Json<T>(string path)
    {
        if (Find(path) is not { } bytes)
        {
            Log.Warn($"Asset not found: {path}");
            return default;
        }
        try
        {
            return JsonSerializer.Deserialize<T>(bytes, JsonOptions);
        }
        catch (JsonException e)
        {
            Log.Warn($"Couldn't read {path} as {typeof(T).Name}: {e.Message}");
            return default;
        }
    }

    /// <summary>A sprite sheet cut into equal cells, read left-to-right, top-to-bottom.</summary>
    public SpriteSheet Sheet(string image, int cellWidth, int cellHeight, params Animation[] animations) =>
        Cached($"{image}#{cellWidth}x{cellHeight}", () => SpriteSheet.Grid(Texture(image), cellWidth, cellHeight, animations));

    /// <summary>A sprite sheet described by a JSON file (Aseprite, TexturePacker or simple frame list).
    /// A missing JSON gives one frame of the whole image, as an "idle" animation.</summary>
    public SpriteSheet Sheet(string image, string json) =>
        Cached($"{image}#{json}", () => SpriteSheet.Parse(Texture(image), Encoding.UTF8.GetString(Load(json, "defaults/missing.json"))));

    /// <summary>The file's bytes, or the engine's default for its kind (with a warning) if no source has it.</summary>
    byte[] Load(string path, string fallback)
    {
        if (Find(path) is { } bytes) return bytes;
        Log.Warn($"Asset not found, using {fallback} instead: {path}");
        return Find(fallback) ?? throw new FileNotFoundException($"Asset not found, and neither is the engine's {fallback}: {path}", path);
    }

    /// <summary>Steps 1-3 of the lookup: the game's zip, its assets folder, then the engine's. Null if none has it.</summary>
    internal byte[]? Find(string path)
    {
        var relative = path.Replace('\\', '/').TrimStart('/');
        if (Path.IsPathRooted(path) || relative.Split('/').Contains(".."))
            throw new UnauthorizedAccessException($"Assets must be inside the game's assets: {path}");

        if (zip?.GetEntry("assets/" + relative) is { } entry)
        {
            using var stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
        return new[] { gameFolder, engineFolder }.Select(folder => Path.Combine(folder, relative)).Where(File.Exists).Select(File.ReadAllBytes).FirstOrDefault();
    }

    T Cached<T>(string key, Func<T> load) where T : notnull
    {
        var k = $"{typeof(T).Name}:{key}";
        if (!cache.TryGetValue(k, out var value)) cache[k] = value = load();
        return (T)value;
    }

    public void Dispose() => zip?.Dispose();
}
