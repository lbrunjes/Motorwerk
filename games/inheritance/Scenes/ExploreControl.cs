using System.Numerics;
using Motorwerk;

namespace Inheritance;

public sealed partial class ExploreScene
{
    const float Radius = 0.28f;
    const float Reach = 1.7f;

    /// <summary>Player 1: walking, interacting, attacking, targeting, and opening the menus.</summary>
    void Control(World w, Frame f)
    {
        var state = State;
        var actions = f.Engine.Actions;
        if (Session.Dirty)
        {
            Session.Dirty = false;
            Refresh(w);
        }
        if (state.PauseReason is { } reason)
        {
            state.PauseReason = null;
            Session.PauseReason = reason;
            f.Engine.Scenes.Push("orders");
            return;
        }
        if (actions.Pressed("menu", 0))
        {
            f.Engine.Scenes.Push("menu");
            return;
        }
        if (actions.Pressed("pause", 0))
        {
            Session.PauseReason = state.Combat ? "Combat paused" : "Paused";
            f.Engine.Scenes.Push("orders");
            return;
        }
        if (!w.Alive(state.Player))
        {
            return;
        }
        var fight = w.Get<Fight>(state.Player);
        if (actions.Pressed("inventory", 0))
        {
            Session.Trade = new(0, "", "inventory", "");
            f.Engine.Scenes.Push("inventory");
            return;
        }
        if (actions.Pressed("journal", 0))
        {
            f.Engine.Scenes.Push("journal");
            return;
        }
        if (!fight.Vitals.Active)
        {
            return;
        }
        Steer(w, state.Player, actions.Direction(0, "left", "right", "up", "down"), fight.Speed);
        if (actions.Pressed("target", 0))
        {
            w.Set(state.Player, fight with { Target = NextTarget(w, state.Player, fight.Target) });
        }
        if (actions.Pressed("attack", 0))
        {
            Attack(w, state.Player);
        }
        state.Focus = FindFocus(w, state.Player);
        if (actions.Pressed("interact", 0) && state.Focus is { } focus)
        {
            Interact(w, f.Engine, focus);
        }
    }

    /// <summary>Co-op: pads 2–8 press Start to take a drone (or give it back), then fly it with their stick.</summary>
    void CoopControl(World w, Frame f)
    {
        var actions = f.Engine.Actions;
        for (var pad = 1; pad < InputState.MaxPads; pad++)
        {
            if (!f.Input.Pads[pad].Connected)
            {
                continue;
            }
            var mine = w.Query<Pilot, Actor>().Where(x => x.A.Pad == pad).Select(x => (Entity?)x.Entity).FirstOrDefault();
            if (actions.Pressed("pause", pad))
            {
                if (mine is { } held)
                {
                    w.Remove<Pilot>(held);
                    Session.DronePilots.Remove(w.Get<Actor>(held).PersonId);
                    State.Say($"Player {pad + 1} hands {w.Get<Actor>(held).Name} back to its AI.", Gfx.PadColors[pad]);
                }
                else
                {
                    var free = w.Query<Actor, Fight>().Where(x => x.A.Role == "drone" && !w.Has<Pilot>(x.Entity) && !x.B.Vitals.Down)
                        .Select(x => (Entity?)x.Entity).FirstOrDefault();
                    if (free is { } drone)
                    {
                        w.Set(drone, new Pilot(pad));
                        Session.DronePilots[w.Get<Actor>(drone).PersonId] = pad;
                        State.Say($"Player {pad + 1} takes control of {w.Get<Actor>(drone).Name}.", Gfx.PadColors[pad]);
                    }
                }
                continue;
            }
            if (mine is not { } e || !w.Get<Fight>(e).Vitals.Active)
            {
                continue;
            }
            var fight = w.Get<Fight>(e);
            Steer(w, e, actions.Direction(pad, "left", "right", "up", "down"), fight.Speed);
            if (actions.Pressed("target", pad))
            {
                w.Set(e, fight with { Target = NextTarget(w, e, fight.Target) });
            }
            if (actions.Pressed("attack", pad))
            {
                Attack(w, e);
            }
            if (actions.Pressed("interact", pad))
            {
                var follow = fight.Order.Kind != "follow";
                w.Set(e, w.Get<Fight>(e) with { Order = follow ? Order.Follow : Order.Hold });
                State.Say($"{w.Get<Actor>(e).Name}: {(follow ? "following" : "holding position")}.", Gfx.PadColors[pad]);
            }
        }
    }

    /// <summary>Moves a piloted body by stick or keys.</summary>
    void Steer(World w, Entity e, Vector2 dir, float speed)
    {
        var body = w.Get<Body>(e);
        var moving = dir.LengthSquared() > 0.05f;
        if (moving)
        {
            dir = dir.LengthSquared() > 1 ? Vector2.Normalize(dir) : dir;
        }
        w.Set(e, body with
        {
            Moving = moving,
            Dir = moving ? Facing(dir) : body.Dir,
        });
        w.Remove<Route>(e);
        Session.Steering[e.Id] = moving ? dir * speed : Vector2.Zero;
    }

    static int Facing(Vector2 d) => Math.Abs(d.X) > Math.Abs(d.Y) ? (d.X < 0 ? 1 : 2) : (d.Y < 0 ? 3 : 0);

    /// <summary>Sets an attack order on the current target, or the nearest hostile, or starts a fight with whoever is in front.</summary>
    void Attack(World w, Entity e)
    {
        var fight = w.Get<Fight>(e);
        var target = fight.Target is { } t && w.Alive(t) && w.Get<Fight>(t).Vitals.Active ? t : NearestEnemy(w, e);
        if (target is null && e == State.Player && State.Focus is { Entity: { } other } && w.Get<Fight>(other).Vitals.Active)
        {
            target = other;
        }
        if (target is not { } chosen)
        {
            State.Say("No one to attack.", Gfx.Dim);
            return;
        }
        var victim = w.Get<Fight>(chosen);
        if (victim.Side is "calm")
        {
            Provoke(w, chosen, e);
        }
        var kind = fight.Order.Kind is "all_out_attack" ? fight.Order.Kind : "attack";
        w.Set(e, fight with
        {
            Target = chosen,
            Order = fight.Order with { Kind = kind },
        });
        if (!State.Combat)
        {
            State.TickTimer = Session.Tuning.TickSeconds * 0.8f;
        }
    }

    /// <summary>The player (or their drone) attacked someone calm: they and their friends here turn hostile.</summary>
    void Provoke(World w, Entity victim, Entity attacker)
    {
        var actor = w.Get<Actor>(victim);
        var person = S.Person(actor.PersonId);
        Entropy.Record(S, "violence", 2, $"attacked {actor.Name}");
        var cause = S.Add(new WorldEvent
        {
            Kind = "assault",
            ActorId = S.Game.PlayerId,
            TargetId = actor.PersonId,
            PlaceId = State.Place.Id,
            At = S.Clock,
            Text = $"You attacked {actor.Name}.",
        });
        Emotions.Push(S, actor.PersonId, S.Game.PlayerId, Feeling.Anger, 8, cause.Id);
        Emotions.Spread(S, actor.PersonId, S.Game.PlayerId, Feeling.Fear, 4, cause.Id);
        foreach (var (e, a, f) in w.Query<Actor, Fight>().ToList())
        {
            var other = S.Person(a.PersonId);
            var friend = e == victim || (person.FactionId is not null && other.FactionId == person.FactionId) || a.Role == "guard";
            if (f.Side == "calm" && friend && !f.Vitals.Down)
            {
                w.Set(e, f with
                {
                    Side = "hostile",
                    Target = attacker,
                });
            }
        }
        State.Say($"{actor.Name} turns on you!", Gfx.Danger);
    }

    Entity? NearestEnemy(World w, Entity from)
    {
        var me = w.Get<Fight>(from);
        var pos = w.Get<Body>(from).Pos;
        return w.Query<Fight, Body>()
            .Where(x => x.Entity != from && x.A.Vitals.Active && Enemies(me.Side, x.A.Side) && Vector2.Distance(pos, x.B.Pos) < 16)
            .OrderBy(x => Vector2.Distance(pos, x.B.Pos))
            .Select(x => (Entity?)x.Entity).FirstOrDefault();
    }

    /// <summary>The nearest enemy who is down but not dead: who hostiles turn on when no one else is standing.</summary>
    Entity? NearestDowned(World w, Entity from)
    {
        var me = w.Get<Fight>(from);
        var pos = w.Get<Body>(from).Pos;
        return w.Query<Fight, Body>()
            .Where(x => x.Entity != from && x.A.Vitals.Down && !x.A.Vitals.Dead && Enemies(me.Side, x.A.Side) && Vector2.Distance(pos, x.B.Pos) < 16)
            .OrderBy(x => Vector2.Distance(pos, x.B.Pos))
            .Select(x => (Entity?)x.Entity).FirstOrDefault();
    }

    static bool Enemies(string a, string b) => (a == "ally" && b == "hostile") || (a == "hostile" && b == "ally");

    /// <summary>Cycles through visible people, hostiles first.</summary>
    Entity? NextTarget(World w, Entity from, Entity? current)
    {
        var pos = w.Get<Body>(from).Pos;
        var list = w.Query<Fight, Body>()
            .Where(x => x.Entity != from && !x.A.Vitals.Down && x.A.Side != "ally" && Vector2.Distance(pos, x.B.Pos) < 14 && State.Sight(pos, x.B.Pos))
            .OrderBy(x => x.A.Side == "hostile" ? 0 : 1).ThenBy(x => Vector2.Distance(pos, x.B.Pos))
            .Select(x => x.Entity).ToList();
        if (list.Count == 0)
        {
            return null;
        }
        var at = current is { } c ? list.IndexOf(c) : -1;
        return list[(at + 1) % list.Count];
    }

    /// <summary>What the interact button would act on: the nearest person, prop or item within reach.</summary>
    Interactable? FindFocus(World w, Entity player)
    {
        var pos = w.Get<Body>(player).Pos;
        var options = new List<Interactable>();
        foreach (var (e, actor, fight) in w.Query<Actor, Fight>())
        {
            if (e == player)
            {
                continue;
            }
            var at = w.Get<Body>(e).Pos;
            if (fight.Vitals.Down)
            {
                options.Add(new("loot", $"Search {actor.Name}", actor.PersonId, at, e));
            }
            else if (fight.Side is "calm" or "fleeing" && actor.Role != "drone")
            {
                options.Add(new("talk", $"Talk to {actor.Name}", actor.PersonId, at, e));
            }
        }
        // Names come from the save, so only look them up for things within reach.
        foreach (var prop in State.Props)
        {
            var at = new Vector2(prop.X + 0.5f, prop.Y + 0.5f);
            if (Vector2.Distance(at, pos) > Reach)
            {
                continue;
            }
            var kind = prop.Kind switch
            {
                _ when LocationGen.ContainerProps.Contains(prop.Kind) => "search",
                "terminal" => "hack",
                "counter" or "chair" or "table" or "bed" or "couch" or "plant" or "pipe" => "",
                _ => "inspect",
            };
            if (kind != "")
            {
                var name = prop.ThingId is { } id ? S.NameOf(id) : prop.Kind;
                options.Add(new(kind, kind switch
                {
                    "search" => $"Search the {name.ToLowerInvariant()}",
                    "hack" => $"Jack into the {name.ToLowerInvariant()}",
                    _ => $"Look at the {name.ToLowerInvariant()}",
                }, prop.Id, at));
            }
        }
        foreach (var item in State.Ground.Where(i => Vector2.Distance(new Vector2(i.GX + 0.5f, i.GY + 0.5f), pos) <= Reach))
        {
            options.Add(new("pickup", $"Pick up {S.NameOf(item.Id)}", item.Id, new Vector2(item.GX + 0.5f, item.GY + 0.5f)));
        }
        return options.Where(o => Vector2.Distance(o.Pos, pos) <= Reach + (o.Kind == "talk" ? 0.6f : 0))
            .OrderBy(o => Vector2.Distance(o.Pos, pos)).FirstOrDefault();
    }

    void Interact(World w, Engine engine, Interactable focus)
    {
        var state = State;
        switch (focus.Kind)
        {
            case "talk":
                Flush();
                Session.TalkTo = focus.Id;
                engine.Scenes.Push("talk");
                break;
            case "loot":
                Flush();
                Interest.Touch(S, focus.Id);
                Session.Trade = new(focus.Id, "pack", "loot", $"{S.NameOf(focus.Id)}'s things");
                engine.Scenes.Push("inventory");
                break;
            case "search":
                Search(engine, state.Props.Single(p => p.Id == focus.Id));
                break;
            case "hack":
                Hack(w, state.Props.Single(p => p.Id == focus.Id));
                break;
            case "inspect":
                var prop = state.Props.Single(p => p.Id == focus.Id);
                var thing = Interest.ThingFor(S, prop);
                Reload(prop.Id);
                var facts = Interest.Inspect(S, thing);
                var known = facts.Count > 0 ? facts : LoreGen.Known(S, thing).TakeLast(1).ToList();
                state.Say(known.Count > 0 ? known[^1].Text : $"Just a {prop.Kind}.", Gfx.Amber);
                break;
            case "pickup":
                var item = state.Ground.Single(i => i.Id == focus.Id);
                if (Inventory.Stow(S, item, S.Game.PlayerId) is null)
                {
                    state.Say("Your pack is full.", Gfx.Amber);
                }
                else
                {
                    state.Ground.Remove(item);
                    state.Say($"Picked up {S.NameOf(item.Id)}.");
                    Interest.Touch(S, item.Id);
                    Quests.Check(S);
                }
                break;
        }
    }

    void Reload(int propId)
    {
        var state = State;
        state.Props = [.. S.Db.Props.Where(p => p.PlaceId == state.Place.Id)];
    }

    /// <summary>Opens a container. Its contents are generated the first time (seeded by the prop, so reloads match).</summary>
    void Search(Engine engine, Prop prop)
    {
        var thing = Interest.ThingFor(S, prop);
        prop = S.Db.Props.Single(p => p.Id == prop.Id);
        if (!prop.Searched)
        {
            var rng = new Rng(Entropy.SeedFor(S, "container", thing));
            var tags = State.Place.Template switch
            {
                "clinic" => new[] { "medical" },
                "corp_lobby" or "corp_floor" or "plaza" => ["corp", "tech"],
                "hideout" => ["weapon", "street"],
                "ruin" => ["corp", "tech", "medical"],
                _ => ["street", "food"],
            };
            if (prop.Kind != "dumpster" || rng.Chance(0.6))
            {
                ItemGen.Loot(S, rng, tags, prop.Kind == "safe" ? rng.Range(2, 4) : rng.Range(0, 3), thing, "prop");
            }
            if (prop.Kind == "safe")
            {
                ItemGen.Give(S, thing, "credstick", rng.Next(), "prop");
            }
            S.Put(prop with { Searched = true });
            Reload(prop.Id);
            // helping yourself to a shop's shelves in front of the owner
            var owner = World.Query<Actor, Fight>().FirstOrDefault(x => x.A.Role == "shopkeeper" && x.B.Side == "calm" && x.B.Vitals.Active);
            if (owner.A is not null && prop.Kind == "shelf")
            {
                Emotions.Push(S, owner.A.PersonId, S.Game.PlayerId, Feeling.Anger, 3);
                Entropy.Record(S, "greed", 1, "stole from a shop");
                State.Say($"{owner.A.Name}: \"Hey! Hands off the stock!\"", Gfx.Danger);
            }
            else
            {
                Entropy.Record(S, "greed", 0.25f, "searched a container");
            }
        }
        Flush();
        Session.Trade = new(thing, "prop", "loot", S.NameOf(thing));
        engine.Scenes.Push("inventory");
    }

    /// <summary>Hacking (a cyberdeck or a neural jack helps). Success finishes hack quests, or skims some credits.</summary>
    void Hack(World w, Prop prop)
    {
        var thing = Interest.ThingFor(S, prop);
        var player = w.Get<Fight>(State.Player);
        var skill = player.Sheet.Value(Book.Current, "hacking", Inventory.ToolBonus(S, S.Game.PlayerId, "hacking"));
        Entropy.Record(S, "tech", 1, "hacked a terminal");
        if (skill < 5)
        {
            State.Say("You don't know where to begin.", Gfx.Amber);
            return;
        }
        var roll = Rolls.Check(player.Sheet, Book.Current, "hacking", skill, Session.Dice);
        if (!roll.Success)
        {
            State.Say($"ACCESS DENIED. ({roll.Roll:00} vs {skill}%)", Gfx.Danger);
            if (roll.Fumble || State.Place.Template.StartsWith("corp"))
            {
                var corp = S.Faction(S.Game.AttackerCorpId);
                S.Put(corp with { Heat = corp.Heat + 1 });
                foreach (var (e, a, f) in w.Query<Actor, Fight>().Where(x => x.A.Role == "guard").ToList())
                {
                    w.Set(e, f with
                    {
                        Side = "hostile",
                        Target = State.Player,
                    });
                }
                State.Say("An alarm whoops somewhere above you.", Gfx.Danger);
            }
            return;
        }
        var done = Quests.Hacked(S, thing);
        if (done.Count > 0)
        {
            State.Say($"The worm slides in. ({string.Join(", ", done.Select(q => q.Title))} complete)", Gfx.Good);
            return;
        }
        if (!prop.Searched)
        {
            var take = 50 + roll.Margin * 40;
            var me = S.Person(S.Game.PlayerId);
            S.Put(me with { Money = me.Money + take });
            S.Put(prop with { Searched = true });
            Reload(prop.Id);
            var facts = Interest.Inspect(S, thing);
            State.Say($"You skim {take}¢ from a slush account.{(facts.Count > 0 ? " " + facts[0].Text : "")}", Gfx.Good);
        }
        else
        {
            State.Say("Nothing else worth taking on this system.", Gfx.Dim);
        }
    }

    /// <summary>AI: calm people wander; allies follow; everyone with an order walks a route to where it needs them.</summary>
    void Think(World w, Frame f)
    {
        var state = State;
        if (!w.Alive(state.Player))
        {
            return;
        }
        var playerPos = w.Get<Body>(state.Player).Pos;
        foreach (var (e, fight, body) in w.Query<Fight, Body>().ToList())
        {
            if (w.Has<Pilot>(e) || !fight.Vitals.Active)
            {
                if (!w.Has<Pilot>(e))
                {
                    Session.Steering[e.Id] = Vector2.Zero;
                }
                continue;
            }
            Vector2? goal = null;
            var stop = 0.3f;
            if (fight.Side == "fleeing")
            {
                var exit = state.Exits.OrderBy(x => Vector2.Distance(new Vector2(x.X, x.Y), body.Pos)).FirstOrDefault();
                goal = exit is null ? null : new Vector2(exit.X + 0.5f, exit.Y + 0.5f);
                stop = 0.1f;
            }
            else if (fight.Target is { } t && w.Alive(t) && fight.Order.Kind is "attack" or "all_out_attack" or "aim" && w.Get<Fight>(t).Vitals.Active)
            {
                var at = w.Get<Body>(t).Pos;
                var reach = fight.Kit.Ranged ? Math.Min(fight.Kit.Weapon!.Weapon!.Range, 8) : 1.1f;
                if (Vector2.Distance(at, body.Pos) > reach || !state.Sight(body.Pos, at))
                {
                    goal = at;
                    stop = fight.Kit.Ranged ? 0.5f : 0.9f;
                }
            }
            else if (fight.Order.Kind is "follow" or "attack" && fight.Side == "ally" && Vector2.Distance(playerPos, body.Pos) > 2.2f && e != state.Player)
            {
                goal = playerPos;
                stop = 1.6f;
            }
            else if (w.TryGet<Wander>(e, out var wander) && fight.Side == "calm" && !state.Combat)
            {
                var timer = wander.Timer - f.Dt;
                if (timer <= 0)
                {
                    var d = Session.Dice;
                    var spot = wander.Home + new Vector2(d.Range(-3, 4), d.Range(-2, 3));
                    if (state.Passable((int)spot.X, (int)spot.Y))
                    {
                        w.Set(e, new Route(state.Path(Tile(body.Pos), Tile(spot), 300), Tile(spot)));
                    }
                    timer = 3 + (float)d.Unit() * 5;
                }
                w.Set(e, wander with { Timer = timer });
            }
            if (goal is { } g)
            {
                var tile = Tile(g);
                if (!w.TryGet<Route>(e, out var route) || route.Goal != tile || route.Steps.Count == 0)
                {
                    w.Set(e, new Route(state.Path(Tile(body.Pos), tile, 1500), tile));
                }
                if (Vector2.Distance(g, body.Pos) <= stop)
                {
                    w.Remove<Route>(e);
                }
            }
            Follow(w, e, fight, body);
        }
    }

    static (int, int) Tile(Vector2 p) => ((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));

    /// <summary>Steps along a route: aim for the next tile's centre, dropping tiles as they're reached.</summary>
    void Follow(World w, Entity e, Fight fight, Body body)
    {
        if (!w.TryGet<Route>(e, out var route) || route.Steps.Count == 0)
        {
            Session.Steering[e.Id] = Vector2.Zero;
            w.Set(e, body with { Moving = false });
            return;
        }
        var next = new Vector2(route.Steps[0].X + 0.5f, route.Steps[0].Y + 0.5f);
        var to = next - body.Pos;
        if (to.Length() < 0.15f)
        {
            w.Set(e, route with { Steps = [.. route.Steps.Skip(1)] });
            return;
        }
        var dir = Vector2.Normalize(to);
        var speed = fight.Side == "calm" ? fight.Speed * 0.4f : fight.Speed;
        Session.Steering[e.Id] = dir * speed;
        w.Set(e, body with
        {
            Moving = true,
            Dir = Facing(dir),
        });
    }

    /// <summary>Applies steering with tile collision, sliding along walls.</summary>
    void Move(World w, Frame f)
    {
        var state = State;
        foreach (var (e, body) in w.Query<Body>().ToList())
        {
            if (!Session.Steering.TryGetValue(e.Id, out var v) || v == Vector2.Zero)
            {
                continue;
            }
            if (w.TryGet<Fight>(e, out var fight) && !fight.Vitals.Active)
            {
                continue;
            }
            var pos = body.Pos;
            var nx = pos with { X = pos.X + v.X * f.Dt };
            if (Free(nx))
            {
                pos = nx;
            }
            var ny = pos with { Y = pos.Y + v.Y * f.Dt };
            if (Free(ny))
            {
                pos = ny;
            }
            w.Set(e, w.Get<Body>(e) with { Pos = pos });
        }

        bool Free(Vector2 p) =>
            state.Passable((int)MathF.Floor(p.X - Radius), (int)MathF.Floor(p.Y - Radius)) &&
            state.Passable((int)MathF.Floor(p.X + Radius), (int)MathF.Floor(p.Y - Radius)) &&
            state.Passable((int)MathF.Floor(p.X - Radius), (int)MathF.Floor(p.Y + Radius)) &&
            state.Passable((int)MathF.Floor(p.X + Radius), (int)MathF.Floor(p.Y + Radius));
    }

    void Animate(World w, Frame f)
    {
        foreach (var (e, body) in w.Query<Body>().ToList())
        {
            w.Set(e, body with
            {
                Walk = body.Moving ? body.Walk + f.Dt : 0,
                Swing = Math.Max(0, body.Swing - f.Dt),
            });
        }
        foreach (var (e, fx) in w.Query<Effect>().ToList())
        {
            if (fx.Age + f.Dt >= fx.Life)
            {
                w.Destroy(e);
            }
            else
            {
                w.Set(e, fx with { Age = fx.Age + f.Dt });
            }
        }
        foreach (var (e, fl) in w.Query<Floater>().ToList())
        {
            if (fl.Age > 1.2f)
            {
                w.Destroy(e);
            }
            else
            {
                w.Set(e, fl with
                {
                    Age = fl.Age + f.Dt,
                    Pos = fl.Pos - new Vector2(0, f.Dt * 0.8f),
                });
            }
        }
        var log = State.Log;
        for (var i = 0; i < log.Count; i++)
        {
            log[i] = log[i] with { Age = log[i].Age + f.Dt };
        }
    }
}
