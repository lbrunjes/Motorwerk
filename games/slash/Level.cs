using System.Numerics;
using Motorwerk;

namespace Slash;

/// <summary>
/// A level as it is stored in the settings file: its name, one string per row of tile codes, who made it, and the
/// background theme ("Auto" picks one from the name).
/// </summary>
public record LevelData(string Name, string[] Rows, string Author = "", string Theme = "Auto");

/// <summary>The tile codes used in <see cref="LevelData.Rows"/>, and what the editor can paint.</summary>
static class Tiles
{
    public const char Empty = '.', Floor = '#', OneWay = '=', Ladder = 'H', RampUp = '/', RampDown = '\\',
        Door = 'D', Start = '@', Spikes = '^', Exit = 'E', Crate = 'C', Barrel = 'B';
    public const char Turret = 'T', Walker = 'W', Patroller = 'P', Flyer = 'F';
    public const char Heart = 'h', Rapid = 'r', Spread = 's', DoubleJump = 'j';

    /// <summary>Every brush in the editor, in palette order.</summary>
    public static readonly (char Code, string Name)[] Palette =
    [
        (Floor, "Floor"), (OneWay, "One-way floor"), (Ladder, "Ladder"), (RampUp, "Ramp up"), (RampDown, "Ramp down"),
        (Door, "Door"), (Start, "Start teleporter"), (Spikes, "Spikes"), (Exit, "Exit teleporter"),
        (Crate, "Crate (solid, smash it open)"), (Barrel, "Barrel (explodes when shot)"),
        (Turret, "Turret monster"), (Walker, "Walker monster (falls off edges)"), (Patroller, "Patrol monster (turns at edges)"),
        (Flyer, "Drone monster (flies at you, breathes fire)"),
        (Heart, "Heart power-up"), (Rapid, "Rapid fire power-up"), (Spread, "Spread shot power-up"), (DoubleJump, "Double jump power-up"),
        (Empty, "Eraser"),
    ];

    public static bool IsMonster(char c) => c is Turret or Walker or Patroller or Flyer;
    public static bool IsPowerUp(char c) => c is Heart or Rapid or Spread or DoubleJump;
    public static bool IsRamp(char c) => c is RampUp or RampDown;
    public static bool IsBreakable(char c) => c is Crate or Barrel;
}

/// <summary>Where a body ended up after <see cref="Level.Move"/>.</summary>
readonly record struct Motion(Vector2 Position, Vector2 Velocity, bool OnGround, bool HitWall);

/// <summary>
/// A tile grid, exactly one screen tall and as wide as it likes, with the collision rules every moving thing uses.
/// The sides of the level are walls; the bottom is open, so falling out is possible.
/// </summary>
sealed class Level
{
    public const float Cell = 40;
    public const int Rows = 18;
    public const int MinCols = 32; // one screen wide
    public const int MaxCols = 400;
    const float StepUp = 14; // how high a walker can step without jumping (the lip where a ramp meets a floor)

    char[,] tiles;

    public string Name { get; set; }
    public string Author { get; set; }
    public string Theme { get; set; }
    public int Cols => tiles.GetLength(0);
    public float Width => Cols * Cell;
    public float Height => Rows * Cell;

    public Level(LevelData data)
    {
        Name = data.Name;
        Author = data.Author ?? "";
        Theme = data.Theme ?? "Auto";
        var rows = data.Rows ?? [];
        var cols = Math.Clamp(rows.Select(r => r?.Length ?? 0).DefaultIfEmpty(0).Max(), MinCols, MaxCols);
        tiles = new char[cols, Rows];
        for (var x = 0; x < cols; x++)
        {
            for (var y = 0; y < Rows; y++)
            {
                var row = y < rows.Length ? rows[y] ?? "" : "";
                var c = x < row.Length ? row[x] : Tiles.Empty;
                tiles[x, y] = Tiles.Palette.Any(p => p.Code == c) ? c : Tiles.Empty;
            }
        }
    }

    /// <summary>A fresh level for the editor: a floor along the bottom, a start and an exit.</summary>
    public static LevelData Blank(string name)
    {
        var rows = Enumerable.Range(0, Rows).Select(y => y >= Rows - 2 ? new string(Tiles.Floor, 48) : new string(Tiles.Empty, 48)).ToArray();
        rows[Rows - 3] = "..@" + new string(Tiles.Empty, 42) + "E..";
        return new LevelData(name, rows);
    }

    /// <summary>The level as stored: trailing empty columns are dropped (but it stays at least a screen wide).</summary>
    public LevelData ToData()
    {
        var used = Enumerable.Range(0, Cols).LastOrDefault(x => Enumerable.Range(0, Rows).Any(y => tiles[x, y] != Tiles.Empty)) + 1;
        var cols = Math.Max(used, MinCols);
        var rows = Enumerable.Range(0, Rows).Select(y => new string([.. Enumerable.Range(0, cols).Select(x => tiles[x, y])])).ToArray();
        return new LevelData(Name, rows, Author, Theme);
    }

    /// <summary>The tile at a grid cell. Off the sides is wall; above and below the level is open air.</summary>
    public char this[int x, int y] => x < 0 || x >= Cols
        ? Tiles.Floor
        : y < 0 || y >= Rows ? Tiles.Empty : tiles[x, y];

    public char At(Vector2 point) => this[(int)MathF.Floor(point.X / Cell), (int)MathF.Floor(point.Y / Cell)];

    public void Set(int x, int y, char c)
    {
        if (x < 0 || y < 0 || x >= Cols || y >= Rows)
        {
            return;
        }
        if (c == Tiles.Start)
        {
            // only one start: painting a new one moves it
            foreach (var (sx, sy, _) in Cells().Where(t => t.C == Tiles.Start).ToList())
            {
                tiles[sx, sy] = Tiles.Empty;
            }
        }
        tiles[x, y] = c;
    }

    /// <summary>Adds empty columns on the right (the editor grows the level as the cursor goes past the end).</summary>
    public void Grow(int extra)
    {
        var bigger = new char[Math.Min(Cols + extra, MaxCols), Rows];
        for (var x = 0; x < bigger.GetLength(0); x++)
        {
            for (var y = 0; y < Rows; y++)
            {
                bigger[x, y] = x < Cols ? tiles[x, y] : Tiles.Empty;
            }
        }
        tiles = bigger;
    }

    /// <summary>Paints every cell in the rectangle between two corners (the editor's box tool).</summary>
    public void FillBox((int X, int Y) a, (int X, int Y) b, char c)
    {
        for (var x = Math.Min(a.X, b.X); x <= Math.Max(a.X, b.X); x++)
        {
            for (var y = Math.Min(a.Y, b.Y); y <= Math.Max(a.Y, b.Y); y++)
            {
                Set(x, y, c);
            }
        }
    }

    /// <summary>Paints the patch of matching tiles touching this cell (the editor's fill tool).</summary>
    public void Flood(int x, int y, char c)
    {
        var from = this[x, y];
        if (from == c || x < 0 || y < 0 || x >= Cols || y >= Rows)
        {
            return;
        }
        var todo = new Stack<(int X, int Y)>([(x, y)]);
        while (todo.TryPop(out var at))
        {
            if (at.X < 0 || at.Y < 0 || at.X >= Cols || at.Y >= Rows || tiles[at.X, at.Y] != from)
            {
                continue;
            }
            Set(at.X, at.Y, c);
            todo.Push((at.X + 1, at.Y));
            todo.Push((at.X - 1, at.Y));
            todo.Push((at.X, at.Y + 1));
            todo.Push((at.X, at.Y - 1));
        }
    }

    public IEnumerable<(int X, int Y, char C)> Cells() =>
        from x in Enumerable.Range(0, Cols)
        from y in Enumerable.Range(0, Rows)
        select (x, y, tiles[x, y]);

    /// <summary>Top-left corner of a grid cell in pixels.</summary>
    public static Vector2 CellPos(int x, int y) => new Vector2(x, y) * Cell;

    /// <summary>Where a body of this size stands on the start tile (or near the left edge if there isn't one).</summary>
    public Vector2 StartPosition(Vector2 size)
    {
        var (x, y, _) = Cells().Where(t => t.C == Tiles.Start).DefaultIfEmpty((1, Rows - 3, Tiles.Start)).First();
        return CellPos(x, y) + new Vector2((Cell - size.X) / 2, Cell - size.Y);
    }

    /// <summary>Floors, and crates and barrels until they're broken.</summary>
    public bool Solid(int x, int y) => this[x, y] is Tiles.Floor or Tiles.Crate or Tiles.Barrel;

    /// <summary>One-way tiles: one-way floors and the top of a ladder. They only hold things up from above.</summary>
    public bool Platform(int x, int y) => this[x, y] == Tiles.OneWay || (this[x, y] == Tiles.Ladder && this[x, y - 1] != Tiles.Ladder);

    /// <summary>The cells a rectangle touches.</summary>
    public IEnumerable<(int X, int Y)> Covered(RectF r) =>
        from x in Enumerable.Range((int)MathF.Floor(r.X / Cell), (int)MathF.Floor((r.X + r.W - 0.01f) / Cell) - (int)MathF.Floor(r.X / Cell) + 1)
        from y in Enumerable.Range((int)MathF.Floor(r.Y / Cell), (int)MathF.Floor((r.Y + r.H - 0.01f) / Cell) - (int)MathF.Floor(r.Y / Cell) + 1)
        select (x, y);

    public bool SolidAt(RectF r) => Covered(r).Any(c => Solid(c.X, c.Y));

    public bool Touches(RectF r, char tile) => Covered(r).Any(c => this[c.X, c.Y] == tile);

    /// <summary>True if a thin strip down the middle of the body is on a ladder.</summary>
    public bool OnLadder(RectF body) => Touches(new RectF(body.Center.X - 4, body.Y, 8, body.H), Tiles.Ladder);

    /// <summary>True if the spot just under the feet would hold a walker up: floor, a one-way tile or a ramp.</summary>
    public bool Supports(Vector2 foot)
    {
        foreach (var probe in new[] { foot + new Vector2(0, 4), foot - new Vector2(0, 4) })
        {
            var (x, y) = ((int)MathF.Floor(probe.X / Cell), (int)MathF.Floor(probe.Y / Cell));
            if (Solid(x, y) || Platform(x, y) || Tiles.IsRamp(this[x, y]))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Moves a body by its velocity: sideways first (stopping at walls, stepping up small lips), then up or down
    /// (landing on floors and one-way tiles), then onto any ramp under its feet.
    /// </summary>
    /// <param name="dropThrough">Fall through one-way tiles (dropping down, or climbing down a ladder).</param>
    public Motion Move(Vector2 pos, Vector2 size, Vector2 vel, float dt, bool wasOnGround, bool dropThrough)
    {
        var hitWall = false;
        var (x, y) = (pos.X + vel.X * dt, pos.Y);
        if (vel.X != 0 && SolidAt(new RectF(new(x, y), size)))
        {
            var step = wasOnGround
                ? Enumerable.Range(1, (int)(StepUp / 2)).Select(s => s * 2f).FirstOrDefault(s => !SolidAt(new RectF(new(x, y - s), size)))
                : 0;
            if (step > 0)
            {
                y -= step;
            }
            else
            {
                x = vel.X > 0 ? MathF.Floor((x + size.X) / Cell) * Cell - size.X - 0.01f : MathF.Floor(x / Cell) * Cell + Cell;
                hitWall = true;
                vel = vel with { X = 0 };
            }
        }

        var feetBefore = y + size.Y;
        y += vel.Y * dt;
        var onGround = false;
        if (vel.Y > 0)
        {
            var land = Landing(x, size.X, feetBefore, y + size.Y, dropThrough);
            if (land is float top)
            {
                y = top - size.Y;
                vel = vel with { Y = 0 };
                onGround = true;
            }
        }
        else if (vel.Y < 0 && SolidAt(new RectF(new(x, y), size)))
        {
            y = MathF.Floor(y / Cell) * Cell + Cell;
            vel = vel with { Y = 0 };
        }

        if (vel.Y >= 0 && RampSurface(x + size.X / 2, y + size.Y, wasOnGround ? 16 : 0) is float surface)
        {
            y = surface - size.Y;
            vel = vel with { Y = 0 };
            onGround = true;
        }
        return new Motion(new(x, y), vel, onGround, hitWall);
    }

    /// <summary>The top of the first floor the feet pass through while falling from feetBefore to feetAfter.</summary>
    float? Landing(float x, float width, float feetBefore, float feetAfter, bool dropThrough)
    {
        var first = (int)MathF.Ceiling((feetBefore - 0.5f) / Cell);
        var last = (int)MathF.Floor(feetAfter / Cell);
        for (var row = first; row <= last; row++)
        {
            for (var col = (int)MathF.Floor(x / Cell); col <= (int)MathF.Floor((x + width - 0.01f) / Cell); col++)
            {
                if (Solid(col, row) || (!dropThrough && Platform(col, row)))
                {
                    return row * Cell;
                }
            }
        }
        return null;
    }

    /// <summary>
    /// The height of the ramp under a foot point, if the foot has sunk into it or is within <paramref name="snap"/>
    /// pixels above it (so walking down a ramp sticks to it instead of bouncing).
    /// </summary>
    float? RampSurface(float footX, float feet, float snap)
    {
        var col = (int)MathF.Floor(footX / Cell);
        var row = (int)MathF.Floor((feet - 0.01f) / Cell);
        float? best = null;
        for (var r = row - 1; r <= row + 1; r++)
        {
            var tile = this[col, r];
            if (!Tiles.IsRamp(tile))
            {
                continue;
            }
            var along = footX - col * Cell;
            var surface = tile == Tiles.RampUp ? r * Cell + Cell - along : r * Cell + along;
            if (feet >= surface - snap && feet <= r * Cell + Cell + 2 && (best is null || surface < best))
            {
                best = surface;
            }
        }
        return best;
    }

    /// <summary>The next door after the one at this cell, in reading order, wrapping round (null if it's the only one).</summary>
    public (int X, int Y)? NextDoor(int x, int y)
    {
        var doors = Cells().Where(t => t.C == Tiles.Door).Select(t => (t.X, t.Y)).OrderBy(d => d.X).ThenBy(d => d.Y).ToList();
        var i = doors.IndexOf((x, y));
        return i < 0 || doors.Count < 2 ? null : doors[(i + 1) % doors.Count];
    }
}

/// <summary>Reading and writing the level list in the settings file (defaults come from config.json).</summary>
static class LevelStore
{
    public static List<LevelData> Load(Engine engine)
    {
        var levels = engine.Settings.Get<List<LevelData>>("levels", []);
        return levels.Count > 0 ? levels : [Level.Blank("Level 1")];
    }

    public static void Save(Engine engine, List<LevelData> levels)
    {
        engine.Settings.Set("levels", levels);
        engine.Settings.Save();
    }
}
