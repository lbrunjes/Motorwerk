using System.Numerics;
using Motorwerk;

namespace Inheritance;

/// <summary>
/// The pause: time stops (the exploration scene isn't updated while this is on top) and player 1 gives orders to
/// themselves and any drone nobody else is flying: the maneuver, the target and where to aim. Changes apply at once;
/// resume with pause or back.
/// </summary>
public sealed class OrdersScene() : Scene(defaults: false)
{
    int row;
    int unit;
    readonly string[] rows = ["Unit", "Order", "Target", "Aim at", "Resume"];

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#07060d");
        Updates.Add(Update);
        Draws.Add(Draw);
    }

    static World? W => Session.ExploreWorld;

    /// <summary>The units player 1 can order: themselves and unpiloted drones.</summary>
    static List<Entity> Units(World w) =>
        [.. w.Query<Actor, Fight>().Where(x => (x.A.Role == "player" || (x.A.Role == "drone" && (!w.Has<Pilot>(x.Entity) || w.Get<Pilot>(x.Entity).Pad == 0))) && !x.B.Vitals.Dead)
            .OrderBy(x => x.A.Role == "player" ? 0 : 1).Select(x => x.Entity)];

    static List<Entity?> Targets(World w, Entity from)
    {
        var pos = w.Get<Body>(from).Pos;
        var side = w.Get<Fight>(from).Side;
        return [null, .. w.Query<Fight, Body>().Where(x => x.Entity != from && x.A.Vitals.Active && x.A.Side != side && Vector2.Distance(pos, x.B.Pos) < 20)
            .OrderBy(x => x.A.Side == "hostile" ? 0 : 1).ThenBy(x => Vector2.Distance(pos, x.B.Pos)).Select(x => (Entity?)x.Entity)];
    }

    void Update(World _, Frame f)
    {
        var actions = f.Engine.Actions;
        if (W is not { } w || actions.Pressed("pause", 0) || actions.Pressed("ui_cancel", 0))
        {
            f.Engine.Scenes.Pop();
            return;
        }
        var units = Units(w);
        if (units.Count == 0)
        {
            f.Engine.Scenes.Pop();
            return;
        }
        unit = Math.Clamp(unit, 0, units.Count - 1);
        if (actions.Pressed("ui_down", 0))
        {
            row = (row + 1) % rows.Length;
        }
        if (actions.Pressed("ui_up", 0))
        {
            row = (row - 1 + rows.Length) % rows.Length;
        }
        var step = (actions.Pressed("ui_right", 0) ? 1 : 0) - (actions.Pressed("ui_left", 0) ? 1 : 0);
        var e = units[unit];
        var fight = w.Get<Fight>(e);
        if (step != 0)
        {
            switch (row)
            {
                case 0:
                    unit = (unit + step + units.Count) % units.Count;
                    break;
                case 1:
                    var kinds = Order.Kinds;
                    var at = Array.IndexOf(kinds, fight.Order.Kind);
                    var kind = kinds[(at + step + kinds.Length) % kinds.Length];
                    w.Set(e, fight with
                    {
                        Order = fight.Order with { Kind = kind },
                        Aim = kind == "aim" ? fight.Aim : 0,
                    });
                    break;
                case 2:
                    var targets = Targets(w, e);
                    var ti = Math.Max(0, targets.IndexOf(fight.Target));
                    w.Set(e, fight with { Target = targets[(ti + step + targets.Count) % targets.Count] });
                    break;
                case 3:
                    var locs = Book.Current.Locations;
                    var li = locs.ToList().FindIndex(l => l.Id == fight.Order.Location);
                    w.Set(e, fight with { Order = fight.Order with { Location = locs[(li + step + locs.Count) % locs.Count].Id } });
                    break;
            }
        }
        if (actions.Pressed("ui_confirm", 0) && row == 4)
        {
            f.Engine.Scenes.Pop();
        }
    }

    void Draw(World _, IRenderer r)
    {
        if (W is not { } w)
        {
            return;
        }
        var units = Units(w);
        if (units.Count == 0)
        {
            return;
        }
        var screen = Gfx.Engine.ScreenSize;
        r.FillRect(new RectF(0, 0, screen.X, screen.Y), new Color(0, 0, 0, 110));
        var box = new RectF(screen.X / 2 - 330, 120, 660, 430);
        Gfx.Panel(r, box);
        r.DrawText("❚❚ " + Session.PauseReason, new Vector2(box.X + 20, box.Y + 14), Gfx.Amber, 22);
        r.DrawText("Time is stopped. Orders repeat every second until changed.", new Vector2(box.X + 20, box.Y + 46), Gfx.Dim, 14);

        var e = units[Math.Clamp(unit, 0, units.Count - 1)];
        var fight = w.Get<Fight>(e);
        var target = fight.Target is { } t && w.Alive(t) ? t : (Entity?)null;
        var values = new[]
        {
            $"◀ {w.Get<Actor>(e).Name} ▶",
            $"◀ {Order.Describe(fight.Order.Kind)} ▶",
            $"◀ {(target is { } tt ? $"{w.Get<Actor>(tt).Name} ({w.Get<Fight>(tt).Side})" : "none")} ▶",
            $"◀ {Book.Current.Location(fight.Order.Location).Name} ({Book.Current.Location(fight.Order.Location).Penalty:+0;-0;0}%) ▶",
            "",
        };
        for (var i = 0; i < rows.Length; i++)
        {
            var y = box.Y + 84 + i * 46;
            if (i == row)
            {
                r.FillRect(new RectF(box.X + 14, y - 4, box.W - 28, 38), new Color(90, 230, 255, 40));
                r.StrokeRect(new RectF(box.X + 14, y - 4, box.W - 28, 38), Gfx.Cyan);
            }
            r.DrawText(rows[i], new Vector2(box.X + 28, y + 4), i == row ? Color.White : Gfx.Dim, 18);
            r.DrawText(values[i], new Vector2(box.X + 160, y + 4), Color.White, 18);
        }

        // the odds, so choices are informed
        var info = new List<string>();
        var me = new Fighter(w.Get<Actor>(e).Name, fight.Sheet, fight.Vitals, fight.Kit, fight.Order, fight.Aim, w.Get<Body>(e).Pos);
        var weapon = fight.Kit.Weapon?.Name ?? "bare hands";
        info.Add($"HP {fight.Vitals.HP}/{fight.Vitals.MaxHP} · Dodge {fight.Sheet.Value(Book.Current, "dodge")}% · {weapon}{(fight.Kit.Ranged ? $" ({fight.Kit.Shots} shots)" : "")}");
        if (target is { } tg)
        {
            var other = w.Get<Fight>(tg);
            var them = new Fighter(w.Get<Actor>(tg).Name, other.Sheet, other.Vitals, other.Kit, other.Order, other.Aim, w.Get<Body>(tg).Pos);
            var chance = Combat.ToHit(me, them, Book.Current);
            var distance = Vector2.Distance(me.Pos, them.Pos);
            var (defense, against) = Combat.Defense(them, fight.Kit.Ranged, Book.Current);
            info.Add($"To hit: {Math.Clamp(chance, 5, 95)}% · range {distance:0.0} yd · {(Combat.InRange(me, them) ? "in reach" : "out of reach")}");
            info.Add($"{them.Name}: HP {other.Vitals.HP}/{other.Vitals.MaxHP} · {(defense == "dodge" ? "dodges" : "parries")} on {against}%");
        }
        for (var i = 0; i < info.Count; i++)
        {
            r.DrawText(info[i], new Vector2(box.X + 24, box.Y + 330 + i * 24), Gfx.Cyan, 15);
        }
        Gfx.Text(w, r, "{ui_up}{ui_down} choose  {ui_left}{ui_right} change  {pause} resume", new Vector2(box.X + 20, box.Y + box.H + 10), Gfx.Dim, 15);
    }
}
