using System.Numerics;
using Motorwerk;

namespace Demo;

/// <summary>
/// A grid level made from two noise fields: one decides where the 墙 (wall) tiles go, the other
/// where coins like to appear. Every open tile is reachable: pockets players couldn't get into
/// are filled with wall.
/// </summary>
sealed class Level
{
    public const float Cell = 40;
    public const string WallGlyph = "墙";
    public const string PalaceGlyph = "宫";
    /// <summary>Trees replace walls in the woods: 木 one tree at the edges, 林 a grove, 森 deep forest.</summary>
    public const string Tree = "木", Grove = "林", Forest = "森";

    readonly bool[,] walls;
    readonly List<(int X, int Y)> spots; // top-left tiles of 2x2 open blocks a player fits in, all connected
    readonly Noise coinField, forestField; // forestField: where the woods are (a third noise field)
    readonly bool[,] palace; // tiles inside a 宫: still solid, but drawn empty
    readonly bool[,] palaceRing; // the 墙 around a 宫, kept as wall (never trees)
    readonly List<Vector2> palaces = [];

    public int Cols { get; }
    public int Rows { get; }

    Level(int seed, Vector2 screen)
    {
        (Cols, Rows) = ((int)(screen.X / Cell), (int)(screen.Y / Cell));
        var wallField = new Noise(seed);
        coinField = new Noise(seed + 1);
        forestField = new Noise(seed + 2);
        walls = new bool[Cols, Rows];
        for (var x = 0; x < Cols; x++)
        {
            for (var y = 1; y < Rows; y++) // the top row stays open for the score line
                walls[x, y] = wallField.Fractal(x * 0.15f, y * 0.15f, octaves: 3) > 0.2f;
        }

        // A player covers up to 2x2 tiles, so find connected 2x2 open blocks and keep the biggest group.
        bool Fits(int x, int y) => x >= 0 && y >= 0 && x + 1 < Cols && y + 1 < Rows
            && !walls[x, y] && !walls[x + 1, y] && !walls[x, y + 1] && !walls[x + 1, y + 1];
        var seen = new bool[Cols, Rows];
        spots = [];
        for (var x = 0; x < Cols; x++)
        {
            for (var y = 0; y < Rows; y++)
            {
                if (seen[x, y] || !Fits(x, y)) continue;
                var region = new List<(int X, int Y)>();
                var todo = new Stack<(int X, int Y)>([(x, y)]);
                seen[x, y] = true;
                while (todo.TryPop(out var at))
                {
                    region.Add(at);
                    foreach (var (nx, ny) in new[] { (at.X + 1, at.Y), (at.X - 1, at.Y), (at.X, at.Y + 1), (at.X, at.Y - 1) })
                    {
                        if (!Fits(nx, ny) || seen[nx, ny]) continue;
                        seen[nx, ny] = true;
                        todo.Push((nx, ny));
                    }
                }
                if (region.Count > spots.Count) spots = region;
            }
        }

        var reachable = new bool[Cols, Rows];
        foreach (var (x, y) in spots)
            reachable[x, y] = reachable[x + 1, y] = reachable[x, y + 1] = reachable[x + 1, y + 1] = true;
        for (var x = 0; x < Cols; x++)
        {
            for (var y = 0; y < Rows; y++)
                walls[x, y] |= !reachable[x, y];
        }

        // A solid 3x3 of wall with wall all around it (5x5 in all) becomes a 宫 in an empty square.
        // Palaces may share their outer ring but never cover another palace's inside.
        palace = new bool[Cols, Rows];
        palaceRing = new bool[Cols, Rows];
        for (var x = 0; x + 5 <= Cols; x++)
        {
            for (var y = 0; y + 5 <= Rows; y++)
            {
                var square = from dx in Enumerable.Range(0, 5) from dy in Enumerable.Range(0, 5) select (X: x + dx, Y: y + dy);
                if (!square.All(t => walls[t.X, t.Y] && !palace[t.X, t.Y])) continue;
                foreach (var (sx, sy) in square) palaceRing[sx, sy] = true;
                for (var dx = 1; dx <= 3; dx++)
                {
                    for (var dy = 1; dy <= 3; dy++)
                        palace[x + dx, y + dy] = true;
                }
                palaces.Add(new Vector2(x + 2, y + 2) * Cell);
            }
        }
    }

    /// <summary>A level for this seed, trying the next seeds if it came out too cramped.</summary>
    public static Level Generate(int seed, Vector2 screen)
    {
        for (; ; seed++)
        {
            var level = new Level(seed, screen);
            if (level.spots.Count >= level.Cols * level.Rows / 3) return level;
        }
    }

    /// <summary>
    /// Every solid tile to draw (palace insides are left out): its top-left corner and its character.
    /// Most are 墙; where the forest noise is high they are trees instead, denser the higher it gets.
    /// Trees block players just like walls.
    /// </summary>
    public IEnumerable<(Vector2 At, string Glyph)> Walls() =>
        from x in Enumerable.Range(0, Cols)
        from y in Enumerable.Range(0, Rows)
        where walls[x, y] && !palace[x, y]
        let woods = palaceRing[x, y] ? -1 : forestField.Fractal(x * 0.12f, y * 0.12f, octaves: 2)
        select (new Vector2(x, y) * Cell, woods switch { > 0.34f => Forest, > 0.22f => Grove, > 0.1f => Tree, _ => WallGlyph });

    /// <summary>Top-left corner of the middle tile of every 宫.</summary>
    public IReadOnlyList<Vector2> Palaces => palaces;

    /// <summary>True if the rectangle touches a wall or leaves the level.</summary>
    public bool Blocked(RectF r)
    {
        for (var x = (int)MathF.Floor(r.X / Cell); x <= (int)MathF.Floor((r.X + r.W - 0.01f) / Cell); x++)
        {
            for (var y = (int)MathF.Floor(r.Y / Cell); y <= (int)MathF.Floor((r.Y + r.H - 0.01f) / Cell); y++)
            {
                if (x < 0 || y < 0 || x >= Cols || y >= Rows || walls[x, y]) return true;
            }
        }
        return false;
    }

    /// <summary>The top-left of the open 2x2 block nearest the target: somewhere a player can stand.</summary>
    public Vector2 SpawnNear(Vector2 target) =>
        spots.Select(s => new Vector2(s.X, s.Y) * Cell).MinBy(p => Vector2.DistanceSquared(p, target));

    /// <summary>The centre of a reachable block, preferring places where the coin noise field is high.</summary>
    public Vector2 CoinSpot(Random random)
    {
        var (X, Y) = Enumerable.Range(0, 8)
            .Select(_ => spots[random.Next(spots.Count)])
            .MaxBy(s => coinField.Sample(s.X * 0.2f, s.Y * 0.2f));
        return new Vector2(X + 1, Y + 1) * Cell;
    }
}
