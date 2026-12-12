using System.Numerics;
using Motorwerk;

namespace Inheritance;

public sealed partial class ExploreScene
{
    /// <summary>
    /// Real time with pause: while any hostile is active nearby, a one-second GURPS turn resolves every
    /// TickSeconds. Within a turn everyone acts in order of Basic Speed and DX, carrying out their current order.
    /// Movement and animation keep running between turns, so it plays in real time.
    /// </summary>
    void CombatClock(World w, Frame f)
    {
        var state = State;
        if (!w.Alive(state.Player))
        {
            return;
        }
        var playerPos = w.Get<Body>(state.Player).Pos;
        var hostiles = w.Query<Fight, Body>().Count(x => x.A.Side == "hostile" && x.A.Vitals.Active && Vector2.Distance(x.B.Pos, playerPos) < 18);
        var engaged = w.Query<Fight>().Any(x => x.A.Target is { } t && w.Alive(t) && x.A.Order.Kind is "attack" or "all_out_attack"
            && w.Get<Fight>(t).Vitals.Active && w.Get<Fight>(x.Entity).Vitals.Active);
        var combat = hostiles > 0 || (engaged && state.Combat);
        if (combat && !state.Combat)
        {
            state.Say("Combat!", Gfx.Danger);
            state.CombatSeconds = 0;
            if (Session.Tuning.AutoPauseCombat && hostiles > 0)
            {
                state.PauseReason = "Combat! Give your orders.";
            }
            foreach (var (e, fight) in w.Query<Fight>().Where(x => x.A.Side == "ally").ToList())
            {
                if (fight.Target is null)
                {
                    w.Set(e, fight with { Target = NearestEnemy(w, e) });
                }
            }
        }
        if (!combat && state.Combat)
        {
            state.Say("The fighting stops.", Gfx.Good);
            AfterCombat(w);
        }
        state.Combat = combat;
        if (!combat)
        {
            return;
        }
        state.TickTimer += f.Dt;
        if (state.TickTimer >= Session.Tuning.TickSeconds)
        {
            state.TickTimer -= Session.Tuning.TickSeconds;
            Turn(w);
        }
    }

    /// <summary>One combat second.</summary>
    void Turn(World w)
    {
        var state = State;
        var dice = Session.Dice;
        state.CombatSeconds++;
        state.Clock += 1 / 60.0;
        var order = w.Query<Fight>().Where(x => !x.A.Vitals.Dead)
            .OrderByDescending(x => Combat.Initiative(x.A.Sheet, Book.Current, dice)).Select(x => x.Entity).ToList();
        foreach (var e in order)
        {
            if (!w.Alive(e))
            {
                continue;
            }
            var fight = w.Get<Fight>(e);
            var vitals = Combat.Recover(ToFighter(w, e), Book.Current, dice);
            fight = fight with { Vitals = vitals };
            w.Set(e, fight);
            if (!vitals.Active)
            {
                continue;
            }
            if (!w.Has<Pilot>(e) || w.Get<Pilot>(e).Pad != 0)
            {
                fight = Decide(w, e, fight);
                w.Set(e, fight);
            }
            if (fight.Kit.Reloading > 0)
            {
                var left = fight.Kit.Reloading - 1;
                var shots = left == 0 ? fight.Kit.Weapon?.Weapon?.Shots ?? 0 : fight.Kit.Shots;
                w.Set(e, fight with { Kit = fight.Kit with { Reloading = left, Shots = shots } });
                if (left == 0 && w.Has<Actor>(e))
                {
                    Floating(w, e, "reloaded", Gfx.Dim);
                }
                continue;
            }
            Act(w, e, fight);
        }
    }

    /// <summary>AI orders: hostiles attack the nearest ally (and flee when badly hurt); allied drones attack the
    /// player's target or the nearest hostile; calm bystanders keep their heads down.</summary>
    Fight Decide(World w, Entity e, Fight fight)
    {
        var actor = w.Get<Actor>(e);
        switch (fight.Side)
        {
            case "hostile":
                if (fight.Vitals.HP < fight.Vitals.MaxHP / 3 && actor.Role is not ("boss" or "player") && Session.Dice.Chance(0.35))
                {
                    State.Say($"{actor.Name} breaks and runs!", Gfx.Amber);
                    return fight with
                    {
                        Side = "fleeing",
                        Target = null,
                    };
                }
                // with no one left standing, they finish off whoever is down
                var target = fight.Target is { } t && w.Alive(t) && w.Get<Fight>(t).Vitals.Active ? t : NearestEnemy(w, e) ?? NearestDowned(w, e);
                var aim = fight.Kit.Ranged && fight.Aim == 0 && target is { } tt && State.Sight(w.Get<Body>(e).Pos, w.Get<Body>(tt).Pos) && Session.Dice.Chance(0.3);
                return fight with
                {
                    Target = target,
                    Order = new Order(aim ? "aim" : actor.Role == "boss" || Session.Dice.Chance(0.8) ? "attack" : "all_out_attack"),
                };
            case "ally" when fight.Order.Kind is not ("follow" or "hold" or "all_out_defense" or "take_cover" or "use_item"):
                var player = w.Alive(State.Player) ? w.Get<Fight>(State.Player).Target : null;
                var pick = player is { } pt && w.Alive(pt) && w.Get<Fight>(pt).Vitals.Active && w.Get<Fight>(pt).Side == "hostile"
                    ? pt
                    : fight.Target is { } ft && w.Alive(ft) && w.Get<Fight>(ft).Vitals.Active ? ft : NearestEnemy(w, e);
                return fight with { Target = pick };
            default:
                return fight;
        }
    }

    /// <summary>Carries out someone's order for this second.</summary>
    void Act(World w, Entity e, Fight fight)
    {
        var name = w.Get<Actor>(e).Name;
        switch (fight.Order.Kind)
        {
            case "aim":
                if (fight.Target is { } at && w.Alive(at) && State.Sight(w.Get<Body>(e).Pos, w.Get<Body>(at).Pos))
                {
                    w.Set(e, fight with { Aim = fight.Aim + 1 });
                    Floating(w, e, "aiming", Gfx.Dim);
                    if (fight.Aim >= 2 && !w.Has<Pilot>(e))
                    {
                        w.Set(e, w.Get<Fight>(e) with { Order = fight.Order with { Kind = "attack" } });
                    }
                }
                return;
            case "use_item":
                UseConsumable(w, e);
                w.Set(e, w.Get<Fight>(e) with { Order = Order.Hold });
                return;
            case "attack" or "all_out_attack":
                break;
            default:
                return;
        }
        // the staggered can still be hit; only hostiles strike someone who is already down
        if (fight.Target is not { } target || !w.Alive(target) || w.Get<Fight>(target).Vitals.Dead
            || (w.Get<Fight>(target).Vitals.Down && fight.Side != "hostile"))
        {
            return;
        }
        var a = ToFighter(w, e);
        var d = ToFighter(w, target);
        var from = w.Get<Body>(e).Pos;
        var to = w.Get<Body>(target).Pos;
        if (!Combat.InRange(a, d) || !State.Sight(from, to))
        {
            return;
        }
        var outcome = Combat.Attack(a, d, Book.Current, Session.Dice);
        var defender = w.Get<Fight>(target);
        w.Set(target, defender with
        {
            Vitals = outcome.Defender,
            Target = defender.Target ?? e,
        });
        w.Set(e, w.Get<Fight>(e) with
        {
            Kit = outcome.Attacker,
            Aim = 0,
        });
        var body = w.Get<Body>(e);
        w.Set(e, body with
        {
            Swing = 0.3f,
            Dir = Facing(to - from),
        });
        var ranged = a.Kit.Ranged;
        if (ranged)
        {
            Fx(w, Sheets.FxMuzzle, 2, Vector2.Lerp(from, to, 0.15f) - new Vector2(0, 0.6f), 0.12f);
        }
        if (outcome.Hit && outcome.Injury > 0)
        {
            Fx(w, Sheets.FxSplat, 1, to - new Vector2(0, 0.5f), 0.4f);
            Floating(w, target, $"-{outcome.Injury}", Gfx.Danger);
        }
        else
        {
            Fx(w, Sheets.FxSpark, 2, to - new Vector2(0, 0.6f), 0.2f);
            Floating(w, target, outcome.Hit ? "blocked" : "miss", Gfx.Dim);
        }
        var color = w.Get<Fight>(e).Side == "ally" ? Color.White : Color.Hex("#ffb0b0");
        Report([.. outcome.Log], color);
        if (outcome.Defender.Down)
        {
            Felled(w, target, e);
        }
    }

    /// <summary>Someone went down: blood on the floor, consequences in the save.</summary>
    void Felled(World w, Entity victim, Entity by)
    {
        var actor = w.Get<Actor>(victim);
        var fight = w.Get<Fight>(victim);
        var killer = w.Get<Fight>(by);
        if (actor.Role == "player")
        {
            State.Say(fight.Vitals.Dead ? "Everything goes dark." : "You hit the ground, hard.", Gfx.Danger);
            return;
        }
        if (actor.Role == "drone" && Session.Tuning.AutoPauseAllyDown)
        {
            State.PauseReason = $"{actor.Name} is down!";
        }
        if (killer.Side == "ally" && fight.Side == "hostile")
        {
            Entropy.Record(S, "violence", fight.Vitals.Dead ? 1 : 0.5f, $"{(fight.Vitals.Dead ? "killed" : "downed")} {actor.Name}");
            var person = S.Person(actor.PersonId);
            if (person.FactionId == S.Game.AttackerCorpId)
            {
                Entropy.Record(S, "exposure", 0.5f, "fought the attacker's people");
            }
            // anyone calm who saw it is frightened of the player now
            foreach (var (_, a, f) in w.Query<Actor, Fight>().Where(x => x.B.Side == "calm" && x.B.Vitals.Active).ToList())
            {
                Emotions.Push(S, a.PersonId, S.Game.PlayerId, Feeling.Fear, 2);
            }
        }
        // the save hears about it now, so a kill quest counts a target that is down as well as one that is dead
        S.Put(S.Person(actor.PersonId) with
        {
            Alive = !fight.Vitals.Dead,
            Injury = fight.Vitals.MaxHP - fight.Vitals.HP,
        });
        Quests.Check(S);
    }

    /// <summary>A medkit, patch or stim from the pack: heals by its dice (First Aid adds for medkits).</summary>
    void UseConsumable(World w, Entity e)
    {
        var actor = w.Get<Actor>(e);
        var item = Inventory.Held(S, actor.PersonId, "pack").FirstOrDefault(i => Book.Current.Items[i.DefId].Use?.Heal is not null);
        if (item is null)
        {
            State.Say($"{actor.Name} has nothing to patch up with.", Gfx.Dim);
            return;
        }
        var heal = Heal(w, e, item);
        State.Say($"{actor.Name} uses {S.NameOf(item.Id)} (+{heal} HP).", Gfx.Good);
    }

    /// <summary>Heals from an item and removes it. Shared with the inventory screen.</summary>
    public int Heal(World w, Entity e, Item item)
    {
        var def = Book.Current.Items[item.DefId];
        var fight = w.Get<Fight>(e);
        var heal = def.Use?.Heal is { } h ? Damage.Parse(h).Roll(Session.Dice) : 0;
        if (def.Use?.Skill is { } skill && Rolls.Test(fight.Sheet, Book.Current, skill, 0, Session.Dice).Success)
        {
            heal += 3;
        }
        if (fight.Sheet.Has("addiction") && item.DefId == "stim")
        {
            heal += 2;
        }
        heal = Math.Max(1, heal);
        var hp = Math.Min(fight.Vitals.MaxHP, fight.Vitals.HP + heal);
        w.Set(e, fight with
        {
            Vitals = fight.Vitals with
            {
                HP = hp,
                Down = fight.Vitals.Down && hp <= 0,
            },
        });
        S.Remove(item);
        Floating(w, e, $"+{heal}", Gfx.Good);
        return heal;
    }

    /// <summary>When a fight ends: a downed player comes round; a downed drone reboots on 1 HP.</summary>
    void AfterCombat(World w)
    {
        foreach (var (e, a, f) in w.Query<Actor, Fight>().Where(x => x.A.Role is "player" or "drone").ToList())
        {
            if (f.Vitals.Down && !f.Vitals.Dead)
            {
                w.Set(e, f with
                {
                    Vitals = f.Vitals with
                    {
                        HP = Math.Max(1, f.Vitals.HP),
                        Down = false,
                        Stunned = false,
                    },
                });
                State.Say(a.Role == "player" ? "You come round, aching." : $"{a.Name} reboots with a whine.", Gfx.Amber);
                State.Clock += a.Role == "player" ? 30 : 0;
            }
        }
        foreach (var (e, f) in w.Query<Fight>().ToList())
        {
            w.Set(e, f with
            {
                Aim = 0,
                Order = f.Side == "ally" && w.Get<Actor>(e).Role == "drone" ? Order.Follow : f.Order,
            });
        }
        Flush();
    }

    Fighter ToFighter(World w, Entity e)
    {
        var f = w.Get<Fight>(e);
        return new(w.Get<Actor>(e).Name, f.Sheet, f.Vitals, f.Kit, f.Order, f.Aim, w.Get<Body>(e).Pos);
    }

    void Report(List<string> lines, Color color)
    {
        foreach (var line in lines)
        {
            State.Say(line, color);
        }
    }

    void Fx(World w, int frame, int frames, Vector2 pos, float life, float scale = 1) =>
        w.Create(new Effect(frame, frames, pos, 0, life, scale));

    void Floating(World w, Entity e, string text, Color color) =>
        w.Create(new Floater(text, color, w.Get<Body>(e).Pos - new Vector2(0, 1.4f), 0));

    /// <summary>Game time, the director, exits, escapes, quest checks, death and victory.</summary>
    /// <summary>Re-reads what the HUD shows from the save (place, money, leads).</summary>
    void ReadHud()
    {
        var state = State;
        state.HudAge = 0;
        state.Hud = (S.NameOf(state.Place.Id),
            S.Db.People.Where(p => p.Id == S.Game.PlayerId).Select(p => p.Money).FirstOrDefault(),
            [.. Quests.Active(S).Take(3)]);
    }

    void Clockwork(World w, Frame f)
    {
        var state = State;
        state.HudAge += f.Dt;
        if (state.HudAge > 0.5f)
        {
            ReadHud();
        }
        if (!w.Alive(state.Player))
        {
            return;
        }
        if (!state.Combat)
        {
            state.Clock += f.Dt * Session.Tuning.MinutesPerSecond;
        }
        state.SinceArrival += f.Dt;
        var player = w.Get<Fight>(state.Player);

        if (player.Vitals.Dead)
        {
            Flush();
            S.Put(S.Game with
            {
                Phase = "dead",
                Ending = $"{S.NameOf(S.Game.PlayerId)} died in {S.NameOf(state.Place.Id)}, {S.NameOf(S.Game.AttackerCorpId)} untouched.",
            });
            Session.EndText = S.Game.Ending;
            f.Engine.Scenes.Switch("cutscene");
            return;
        }

        // out of a fight, the party slowly mends: a hit point every so many game minutes (drones self-repair too)
        if (state.Combat)
        {
            state.LastHeal = state.Clock;
        }
        else if (state.Clock - state.LastHeal >= Session.Tuning.HealMinutes)
        {
            state.LastHeal = state.Clock;
            foreach (var (e, fight) in w.Query<Fight>().Where(x => x.A.Side == "ally" && !x.A.Vitals.Down && x.A.Vitals.HP < x.A.Vitals.MaxHP).ToList())
            {
                w.Set(e, fight with { Vitals = fight.Vitals with { HP = fight.Vitals.HP + 1 } });
            }
        }

        // the director looks in shortly after arrival and then every ten game minutes
        var arrival = !state.ArrivalChecked && state.SinceArrival > 0.6f;
        if (arrival || (!state.Combat && state.Clock - state.LastCheck >= 10))
        {
            state.ArrivalChecked = true;
            state.LastCheck = state.Clock;
            S.Put(S.Game with { Clock = state.Clock });
            foreach (var beat in Director.Tick(S, Session.Dice, arrival, Session.Tuning))
            {
                state.Say(beat.Message, beat.Kind == "threat" ? Gfx.Danger : Gfx.Amber);
                foreach (var id in beat.Spawned)
                {
                    Spawn(S.Person(id));
                }
                if (beat.Kind is "plot" or "threat" && player.Sheet.Has("danger_sense") && beat.Kind == "threat")
                {
                    state.PauseReason = "Danger sense: something's coming.";
                }
            }
            foreach (var q in Quests.Check(S))
            {
                state.Say($"Quest complete: {q.Title}", Gfx.Good);
            }
            if (Director.Victory(S) is { } ending)
            {
                Flush();
                S.Put(S.Game with
                {
                    Phase = "won",
                    Ending = ending,
                });
                Session.EndText = ending;
                f.Engine.Scenes.Switch("cutscene");
                return;
            }
        }

        // the fleeing get away through the nearest exit
        foreach (var (e, fight, body) in w.Query<Fight, Body>().Where(x => x.A.Side == "fleeing").ToList())
        {
            if (state.Exits.Any(x => Vector2.Distance(new Vector2(x.X + 0.5f, x.Y + 0.5f), body.Pos) < 0.8f))
            {
                var actor = w.Get<Actor>(e);
                var from = S.Person(actor.PersonId).PlaceId;
                S.Put(S.Person(actor.PersonId) with
                {
                    PlaceId = null,
                    Stance = "calm",
                    Injury = fight.Vitals.MaxHP - fight.Vitals.HP,
                });
                if (from is { } fled)
                {
                    Quests.Escaped(S, actor.PersonId, fled, body.Pos.X, body.Pos.Y);
                    state.Ground = [.. S.Db.Items.Where(i => i.HolderId == fled && i.Slot == "ground")];
                }
                Entropy.Record(S, "mercy", 1, $"let {actor.Name} escape");
                Emotions.Push(S, actor.PersonId, S.Game.PlayerId, Feeling.Fear, 4);
                state.Say($"{actor.Name} escapes.", Gfx.Amber);
                w.Destroy(e);
            }
        }

        // walking onto an exit goes through it
        var pos = w.Get<Body>(state.Player).Pos;
        var tile = Tile(pos);
        var exit = state.Exits.FirstOrDefault(x => (x.X, x.Y) == tile);
        if (exit is not null && player.Vitals.Active)
        {
            Travel(f.Engine, exit);
        }
    }
}
