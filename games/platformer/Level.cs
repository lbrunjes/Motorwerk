namespace Platformer;

/// <summary>The tile types. A level stores each as one base-36 character, so the numbers must not change.</summary>
public enum Tile : byte
{
    Empty,
    Solid,
    Platform,   // one-way: jump up through it, hold down + jump to drop through
    Spike,
    Lever,      // "use" next to it flips the level's switch
    BlockA,     // red: solid while the switch is ON
    BlockB,     // blue: solid while the switch is OFF
    Spawn,
    Goal,       // every player must reach one to end the level
    Checkpoint, // touching it makes it that player's respawn point
    Elevator,   // 'a': a row of them is one platform that rises to the ceiling and comes back
    StairsR,    // 'b': stairs going up to the right
    StairsL,    // 'c': stairs going up to the left
    Crate,      // 'd': pushable crate
    Mover,      // 'e': a row of them is one platform that slides right and comes back
    Stop,       // 'f': stops elevators and movers; players and crates pass through
    Ladder,     // 'g': hold up to climb; the top rung can be stood on
}

/// <summary>A tile for the editor's palette: its name and the key that selects it (shown in the palette).</summary>
public sealed record TileDef(Tile Id, string Name, string Key);

/// <summary>
/// A level: a grid of tiles, row by row from the top. Id is its number in the level store (null until saved).
/// The tile array is edited in place by the editor; copy it (<see cref="Copy"/>) to keep a snapshot.
/// </summary>
public sealed record Level(string Name, int Width, int Height, Tile[] Tiles, int? Id = null)
{
    public const int TileSize = 32;
    public const int MaxPlayers = 8;
    public const int MaxSize = 1000;

    public static readonly TileDef[] Defs =
    [
        new(Tile.Empty, "Eraser", "0"),
        new(Tile.Solid, "Ground", "1"),
        new(Tile.Platform, "One-way platform", "2"),
        new(Tile.Spike, "Spikes", "3"),
        new(Tile.Lever, "Lever (use)", "4"),
        new(Tile.BlockA, "Red block (solid when ON)", "5"),
        new(Tile.BlockB, "Blue block (solid when OFF)", "6"),
        new(Tile.Spawn, "Player spawn", "7"),
        new(Tile.Goal, "Goal (ends level)", "8"),
        new(Tile.Checkpoint, "Checkpoint", "9"),
        new(Tile.Elevator, "Elevator (rises to ceiling)", "E"),
        new(Tile.StairsR, "Stairs up-right", "]"),
        new(Tile.StairsL, "Stairs up-left", "["),
        new(Tile.Crate, "Pushable crate", "C"),
        new(Tile.Mover, "Moving platform (goes right)", "M"),
        new(Tile.Stop, "Platform stop (players pass)", "X"),
        new(Tile.Ladder, "Ladder", "L"),
    ];

    public static Level Create(int width, int height, string name) => new(name, width, height, new Tile[width * height]);

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public Tile this[int x, int y] => InBounds(x, y) ? Tiles[y * Width + x] : Tile.Empty;

    /// <summary>Sets a tile; returns false if it's outside the level or already that tile.</summary>
    public bool Set(int x, int y, Tile tile)
    {
        if (!InBounds(x, y) || Tiles[y * Width + x] == tile)
        {
            return false;
        }
        Tiles[y * Width + x] = tile;
        return true;
    }

    public Level Copy() => this with { Tiles = [.. Tiles] };

    /// <summary>A resized copy that keeps the bottom-left corner where it was (where the ground usually is).</summary>
    public Level Resize(int width, int height)
    {
        var resized = Create(width, height, Name) with { Id = Id };
        var dy = height - Height;
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                resized.Set(x, y + dy, this[x, y]);
            }
        }
        return resized;
    }

    /// <summary>The spawn tiles, left to right: players use them in that order.</summary>
    public List<(int X, int Y)> Spawns() =>
        [.. Enumerable.Range(0, Width * Height).Where(i => Tiles[i] == Tile.Spawn).Select(i => (X: i % Width, Y: i / Width)).OrderBy(s => s.X).ThenBy(s => s.Y)];

    /// <summary>The level as its file format: one string of base-36 tile ids per row.</summary>
    public LevelFile ToFile() => new(
        LevelFile.FormatName,
        1,
        Name,
        Width,
        Height,
        [.. Enumerable.Range(0, Height).Select(y => string.Concat(Enumerable.Range(0, Width).Select(x => Base36[(int)this[x, y]])))]);

    const string Base36 = "0123456789abcdefghijklmnopqrstuvwxyz";

    /// <summary>Reads a level file. Unknown tile ids become empty. Check it with <see cref="LevelFile.Problem"/> first.</summary>
    public static Level FromFile(LevelFile file, int? id = null)
    {
        var level = Create(file.Width, file.Height, file.Name.Trim()) with { Id = id };
        for (var y = 0; y < file.Height; y++)
        {
            for (var x = 0; x < file.Width; x++)
            {
                var v = Base36.IndexOf(char.ToLowerInvariant(file.Rows[y][x]));
                level.Set(x, y, v >= 0 && v < Defs.Length ? (Tile)v : Tile.Empty);
            }
        }
        return level;
    }

    /// <summary>A new level: two rows of ground and one spawn.</summary>
    public static Level Blank(int width, int height, string name)
    {
        var level = Create(width, height, name);
        for (var x = 0; x < width; x++)
        {
            level.Set(x, height - 1, Tile.Solid);
            level.Set(x, height - 2, Tile.Solid);
        }
        level.Set(2, height - 3, Tile.Spawn);
        return level;
    }

    /// <summary>The built-in level, played if no levels can be loaded.</summary>
    public static Level Default()
    {
        const int w = 64, h = 22;
        var level = Create(w, h, "default");
        void Fill(int x0, int y0, int x1, int y1, Tile t)
        {
            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0; x <= x1; x++)
                {
                    level.Set(x, y, t);
                }
            }
        }
        Fill(0, 18, w - 1, h - 1, Tile.Solid);   // floor
        Fill(26, 18, 29, 20, Tile.Empty);         // spike pit
        Fill(26, 20, 29, 20, Tile.Spike);
        Fill(6, 14, 11, 14, Tile.Platform);
        Fill(10, 16, 14, 16, Tile.Platform);      // climbing platforms
        Fill(13, 11, 19, 11, Tile.Platform);
        level.Set(16, 10, Tile.Lever);
        Fill(20, 11, 31, 11, Tile.BlockA);        // bridge appears when ON
        Fill(32, 8, 41, 8, Tile.Solid);
        Fill(34, 15, 36, 17, Tile.Solid);         // steps
        Fill(37, 13, 39, 17, Tile.Solid);
        Fill(46, 12, 46, 17, Tile.BlockB);        // wall disappears when ON
        level.Set(50, 17, Tile.Lever);
        Fill(52, 14, 56, 14, Tile.Platform);
        Fill(56, 10, 61, 10, Tile.Platform);
        level.Set(60, 9, Tile.Goal);
        Fill(44, 5, 49, 5, Tile.BlockA);
        for (var i = 0; i < MaxPlayers; i++)
        {
            level.Set(2 + i, 17, Tile.Spawn);
        }
        return level;
    }
}

/// <summary>A level as it is stored: JSON with one string per row, each character a tile id in base 36.</summary>
public sealed record LevelFile(string Format, int Version, string Name, int Width, int Height, string[] Rows)
{
    public const string FormatName = "platformer-level";

    /// <summary>What's wrong with the file, or null if it's a valid level.</summary>
    public string? Problem()
    {
        if (Format != FormatName)
        {
            return $"format must be \"{FormatName}\"";
        }
        if (string.IsNullOrWhiteSpace(Name) || Name.Trim().Length > 100)
        {
            return "name must be 1-100 characters";
        }
        if (Width is < 1 or > Level.MaxSize || Height is < 1 or > Level.MaxSize)
        {
            return $"width and height must be 1-{Level.MaxSize}";
        }
        if (Rows is null || Rows.Length != Height)
        {
            return "rows must have one string per row of the level";
        }
        if (Rows.Any(row => row is null || row.Length != Width))
        {
            return "every row must be exactly width characters long";
        }
        if (Rows.Any(row => row.Any(c => !char.IsAsciiDigit(c) && !char.IsAsciiLetterLower(c))))
        {
            return "rows may only contain tile ids 0-9 and a-z";
        }
        return null;
    }
}
