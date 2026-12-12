using System.Numerics;
using Motorwerk;

namespace Inheritance;

// ECS components for the exploration scene. Positions are in tiles (the centre of a person's feet).

/// <summary>Links an entity to the person row it was loaded from.</summary>
public sealed record Actor(int PersonId, string Name, string Role);

public sealed record Body(Vector2 Pos, int Dir = 0, float Walk = 0, bool Moving = false, float Swing = 0);

public sealed record Appearance(Look? Look, string Model, int Gear);

/// <summary>Everything about someone that matters in a fight. Side is "ally", "hostile", "calm" or "fleeing".</summary>
public sealed record Fight(Sheet Sheet, Vitals Vitals, Kit Kit, Order Order, Entity? Target, int Aim, string Side, float Speed);

/// <summary>Driven by a gamepad: 0 is the protagonist, 1–7 are co-op players flying drones.</summary>
public sealed record Pilot(int Pad);

/// <summary>Where an AI is walking: the tiles left to step through.</summary>
public sealed record Route(IReadOnlyList<(int X, int Y)> Steps, (int X, int Y) Goal);

public sealed record Wander(Vector2 Home, float Timer);

/// <summary>A one-shot animation from fx.png.</summary>
public sealed record Effect(int Frame, int Frames, Vector2 Pos, float Age, float Life, float Scale = 1);

/// <summary>A number or word that drifts up from someone (damage, "Missed").</summary>
public sealed record Floater(string Text, Color Color, Vector2 Pos, float Age);

/// <summary>Something the player can act on with the interact button.</summary>
public sealed record Interactable(string Kind, string Label, int Id, Vector2 Pos, Entity? Entity = null);

/// <summary>Scene-wide state for the place being explored.</summary>
public sealed class ExploreState
{
    public Place Place { get; set; } = new();
    public long Seed { get; set; }
    public List<Exit> Exits { get; set; } = [];
    public List<Prop> Props { get; set; } = [];
    public List<Item> Ground { get; set; } = [];
    public HashSet<(int, int)> Solid { get; set; } = [];
    /// <summary>Each tile's frames, bottom first: the floor or wall, then its decals. Worked out once per place from seeds.</summary>
    public int[][] Layers { get; set; } = [];
    public List<TileDetail.Greeble> Greebles { get; set; } = [];
    public Entity Player { get; set; }
    public Vector2 Camera { get; set; }
    public bool Combat { get; set; }
    public float TickTimer { get; set; }
    public int CombatSeconds { get; set; }
    public double Clock { get; set; }
    public double LastCheck { get; set; }
    /// <summary>Game time of the last point of natural healing.</summary>
    public double LastHeal { get; set; }
    public float SinceArrival { get; set; }
    public bool ArrivalChecked { get; set; }
    public Interactable? Focus { get; set; }
    public List<(string Text, float Age, Color Color)> Log { get; } = [];
    /// <summary>Set by an auto-pause trigger: the orders menu opens on the next frame with this reason.</summary>
    public string? PauseReason { get; set; }
    /// <summary>What the HUD shows from the save; re-read twice a second, not every frame.</summary>
    public (string Place, int Money, List<Quest> Leads) Hud { get; set; } = ("", 0, []);
    public float HudAge { get; set; } = float.MaxValue;

    public void Say(string text, Color? color = null)
    {
        Log.Add((text, 0, color ?? Color.White));
        if (Log.Count > 40)
        {
            Log.RemoveAt(0);
        }
    }

    public bool Passable(int x, int y) => LocationGen.Walkable(LocationGen.Tile(Place, x, y)) && !Solid.Contains((x, y));

    /// <summary>Line of sight between two tile positions: walls block it, props don't.</summary>
    public bool Sight(Vector2 a, Vector2 b)
    {
        var steps = (int)(Vector2.Distance(a, b) * 3) + 1;
        for (var i = 1; i < steps; i++)
        {
            var p = Vector2.Lerp(a, b, i / (float)steps);
            if (LocationGen.Tile(Place, (int)p.X, (int)p.Y) is '#' or 'W' or '~')
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Breadth-first path over passable tiles (8 directions, no corner cutting). Empty if unreachable.</summary>
    public List<(int X, int Y)> Path((int X, int Y) from, (int X, int Y) to, int limit = 2000)
    {
        if (from == to)
        {
            return [];
        }
        var came = new Dictionary<(int, int), (int, int)> { [from] = from };
        var queue = new Queue<(int X, int Y)>();
        queue.Enqueue(from);
        (int, int)? reached = null;
        var best = from;
        var bestDist = int.MaxValue;
        while (queue.Count > 0 && came.Count < limit)
        {
            var c = queue.Dequeue();
            var d = Math.Abs(c.X - to.X) + Math.Abs(c.Y - to.Y);
            if (d < bestDist)
            {
                (best, bestDist) = (c, d);
            }
            if (c == to)
            {
                reached = c;
                break;
            }
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) })
            {
                var n = (c.X + dx, c.Y + dy);
                if (came.ContainsKey(n) || !(Passable(n.Item1, n.Item2) || n == to))
                {
                    continue;
                }
                if (dx != 0 && dy != 0 && (!Passable(c.X + dx, c.Y) || !Passable(c.X, c.Y + dy)))
                {
                    continue;
                }
                came[n] = c;
                queue.Enqueue(n);
            }
        }
        var end = reached ?? best;
        var path = new List<(int X, int Y)>();
        for (var at = end; at != from; at = came[at])
        {
            path.Add(at);
        }
        path.Reverse();
        return path;
    }
}
