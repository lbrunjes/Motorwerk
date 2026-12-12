using System.Numerics;
using Motorwerk;

namespace Inheritance;

/// <summary>
/// The game proper: one place at a time, loaded from the save. Exploration runs in real time; when hostiles are
/// active the GURPS combat clock starts ticking one-second turns (see ExploreCombat.cs) and the player can pause
/// to give orders. Walking onto an exit writes everything back to the save, generates the place behind it if
/// nobody has been there yet, and reloads this scene there.
/// </summary>
public sealed partial class ExploreScene() : Scene(defaults: false)
{
    Store S => Session.S;
    ExploreState State => World.Res<ExploreState>();

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#07060d");
        Session.ExploreWorld = World;
        Session.Explore = this;
        Session.Steering.Clear();
        Load();
        Updates.Add(Control);
        Updates.Add(CoopControl);
        Updates.Add(Think);
        Updates.Add(Move);
        Updates.Add(CombatClock);
        Updates.Add(Animate);
        Updates.Add(Clockwork);
        Draws.Add(DrawWorld);
        Draws.Add(DrawHud);
    }

    public override void Exit(Engine engine)
    {
        // Leaving exploration (travel, death, victory) is a save point; overlays only flush into memory.
        if (Session.Store is not null)
        {
            if (S.Game.Phase == "playing")
            {
                Flush();
            }
            Session.Save();
        }
        if (Session.ExploreWorld == World)
        {
            Session.ExploreWorld = null;
            Session.Explore = null;
        }
    }

    /// <summary>Builds the entities for the current place from the save.</summary>
    void Load()
    {
        var game = S.Game;
        var place = LocationGen.Repair(S, S.Place(game.PlaceId));
        var state = State;
        state.Place = place;
        state.Seed = S.Thing(place.Id).Seed;
        state.Exits = [.. S.Db.Exits.Where(e => e.FromId == place.Id)];
        state.Props = [.. S.Db.Props.Where(p => p.PlaceId == place.Id)];
        state.Ground = [.. S.Db.Items.Where(i => i.HolderId == place.Id && i.Slot == "ground")];
        state.Solid = [.. state.Props.Where(p => LocationGen.SolidProps.Contains(p.Kind)).Select(p => (p.X, p.Y))];
        state.Clock = game.Clock;
        state.Layers = TileDetail.Layers(place, state.Seed);
        state.Greebles = TileDetail.Greebles(place, state.Seed, state.Exits.Select(e => (e.X, e.Y)).ToHashSet());
        ReadHud();
        state.LastCheck = game.Clock;
        state.LastHeal = game.Clock;
        if (!place.Visited)
        {
            S.Put(place with { Visited = true });
        }
        foreach (var person in S.Db.People.Where(p => p.PlaceId == place.Id).ToList())
        {
            Spawn(Unstuck(person));
        }
        state.Say($"— {S.NameOf(place.Id)} —", Gfx.Cyan);
    }

    /// <summary>Someone saved standing in a wall, a prop or an exit is moved to the nearest open floor.</summary>
    Person Unstuck(Person person)
    {
        var state = State;
        var r = Radius;
        var corners = new[] { (-r, -r), (r, -r), (-r, r), (r, r) };
        if (corners.All(c => state.Passable((int)MathF.Floor(person.X + c.Item1), (int)MathF.Floor(person.Y + c.Item2))) &&
            LocationGen.Tile(state.Place, (int)person.X, (int)person.Y) != 'D')
        {
            return person;
        }
        var (x, y) = LocationGen.Arrival(state.Place, (int)person.X, (int)person.Y, state.Solid);
        return S.Put(person with
        {
            X = x + 0.5f,
            Y = y + 0.5f,
        });
    }

    /// <summary>Makes the entity for a person in this place.</summary>
    Entity Spawn(Person person)
    {
        var weapon = Inventory.Weapon(S, person.Id);
        var book = Book.Current;
        var maxHp = person.Sheet.Value(book, "hp");
        var hp = maxHp - person.Injury;
        var vitals = new Vitals(hp, maxHp, Down: !person.Alive || hp <= 0 && person.Role != "player", Dead: !person.Alive);
        var kit = new Kit(weapon?.Def, weapon?.Item.Id ?? 0, weapon?.Item.Shots ?? 0,
            Inventory.Armor(S, person.Id, "body"), Inventory.Armor(S, person.Id, "head"), Look.GearFor(weapon?.Def));
        var enc = person.Sheet.Encumbrance(book, Inventory.Weight(S, person.Id));
        var side = person.Role is "player" or "drone" ? "ally" : person.Stance;
        var order = person.Role == "drone" ? Order.Follow : new Order("attack");
        var e = World.Create(
            new Actor(person.Id, S.NameOf(person.Id), person.Role),
            new Body(new Vector2(person.X, person.Y)),
            new Appearance(person.Role == "drone" ? null : Look.Decode(person.Look), person.Model, kit.Gear),
            new Fight(person.Sheet, vitals, kit, order, null, 0, side, person.Sheet.Move(book, enc) * Session.Tuning.WalkScale));
        if (person.Role == "player")
        {
            World.Set(e, new Pilot(0));
            State.Player = e;
        }
        else if (person.Role == "drone" && Session.DronePilots.TryGetValue(person.Id, out var pad))
        {
            World.Set(e, new Pilot(pad));
        }
        else if (person.Role is "npc" or "shopkeeper")
        {
            World.Set(e, new Wander(new Vector2(person.X, person.Y), (float)Session.Dice.Unit() * 4));
        }
        return e;
    }

    /// <summary>After the inventory or a conversation: re-read ground items, props, and everyone's gear.</summary>
    void Refresh(World w)
    {
        var state = State;
        state.HudAge = float.MaxValue;
        state.Ground = [.. S.Db.Items.Where(i => i.HolderId == state.Place.Id && i.Slot == "ground")];
        state.Props = [.. S.Db.Props.Where(p => p.PlaceId == state.Place.Id)];
        foreach (var (e, actor, fight) in w.Query<Actor, Fight>().ToList())
        {
            var person = S.Person(actor.PersonId);
            var weapon = Inventory.Weapon(S, person.Id);
            var book = Book.Current;
            var kit = new Kit(weapon?.Def, weapon?.Item.Id ?? 0, weapon?.Item.Id == fight.Kit.WeaponItem ? fight.Kit.Shots : weapon?.Item.Shots ?? 0,
                Inventory.Armor(S, person.Id, "body"), Inventory.Armor(S, person.Id, "head"), Look.GearFor(weapon?.Def));
            var enc = person.Sheet.Encumbrance(book, Inventory.Weight(S, person.Id));
            var maxHp = person.Sheet.Value(book, "hp");
            var vitals = actor.Role == "player" && person.Injury != fight.Vitals.MaxHP - fight.Vitals.HP && person.Injury == 0
                ? fight.Vitals with { HP = maxHp, Down = false }
                : fight.Vitals;
            w.Set(e, fight with
            {
                Kit = kit,
                Vitals = vitals,
                Speed = person.Sheet.Move(book, enc) * Session.Tuning.WalkScale,
            });
            w.Set(e, w.Get<Appearance>(e) with { Gear = kit.Gear });
        }
    }

    /// <summary>Writes positions, wounds, ammo, sides and the clock back to the save.</summary>
    public void Flush()
    {
        var state = State;
        var people = new List<Person>();
        var items = new List<Item>();
        foreach (var (e, actor, body) in World.Query<Actor, Body>())
        {
            var fight = World.Get<Fight>(e);
            var person = S.Db.People.SingleOrDefault(p => p.Id == actor.PersonId);
            if (person is null)
            {
                continue;
            }
            people.Add(person with
            {
                X = body.Pos.X,
                Y = body.Pos.Y,
                Injury = Math.Max(0, fight.Vitals.MaxHP - fight.Vitals.HP),
                Alive = !fight.Vitals.Dead,
                Stance = person.Role is "player" or "drone" ? person.Stance : fight.Side,
            });
            if (fight.Kit.WeaponItem != 0 && S.Db.Items.SingleOrDefault(i => i.Id == fight.Kit.WeaponItem) is { } weapon && weapon.Shots != fight.Kit.Shots)
            {
                items.Add(weapon with { Shots = fight.Kit.Shots });
            }
        }
        S.PutRange(people);
        S.PutRange(items);
        S.Put(S.Game with { Clock = state.Clock });
    }

    /// <summary>Goes through an exit: generates the place behind it if needed, and takes the party along.</summary>
    void Travel(Engine engine, Exit exit)
    {
        var state = State;
        if (exit.Locked)
        {
            var player = World.Get<Fight>(state.Player);
            var card = S.Db.Items.Any(i => i.HolderId == S.Game.PlayerId && i.DefId == "keycard");
            var skill = player.Sheet.Value(Book.Current, "lockpicking", Inventory.ToolBonus(S, S.Game.PlayerId, "lockpicking"));
            if (!card && !Rolls.Check(player.Sheet, Book.Current, "lockpicking", skill, Session.Dice).Success)
            {
                state.Say($"The {exit.Label.ToLowerInvariant()} is locked. (Lockpicking {skill}% failed.)", Gfx.Amber);
                Push(state.Player, exit);
                return;
            }
            Entropy.Record(S, "stealth", 1, "opened a lock");
            state.Say(card ? "Your keycard flashes green." : "The lock clicks open.", Gfx.Good);
            S.Put(exit with { Locked = false });
        }
        if (state.Combat)
        {
            Entropy.Record(S, "stealth", 0.5f, "fled a fight");
        }
        Flush();
        var target = LocationGen.Repair(S, LocationGen.Enter(S, S.Db.Exits.Single(e => e.Id == exit.Id)));
        var arrive = S.Db.Exits.Single(e => e.Id == exit.Id);
        var party = World.Query<Actor, Fight>()
            .Where(x => x.A.Role is "player" or "drone" && !x.B.Vitals.Dead && (x.A.Role == "player" || !x.B.Vitals.Down))
            .Select(x => x.A.PersonId).ToList();
        var i = 0;
        foreach (var id in party)
        {
            var offset = id == S.Game.PlayerId ? Vector2.Zero : new Vector2((i++ % 3) - 1, i > 3 ? 1 : 0) * 0.6f;
            S.Put(S.Person(id) with
            {
                PlaceId = target.Id,
                X = arrive.ToX + 0.5f + offset.X,
                Y = arrive.ToY + 0.5f + offset.Y,
            });
        }
        S.Put(S.Game with { PlaceId = target.Id });
        Interest.Touch(S, target.Id);
        Quests.Check(S);
        engine.Scenes.Switch("explore");
    }

    /// <summary>Nudges someone back off an exit they couldn't use.</summary>
    void Push(Entity e, Exit exit)
    {
        var arrival = LocationGen.Arrival(State.Place, exit.X, exit.Y, State.Solid);
        World.Set(e, World.Get<Body>(e) with { Pos = new Vector2(arrival.X + 0.5f, arrival.Y + 0.5f) });
    }

    Entity? EntityOf(int personId) =>
        World.Query<Actor>().Where(x => x.A.PersonId == personId).Select(x => (Entity?)x.Entity).FirstOrDefault();

    public static Color SideColor(string side) => side switch
    {
        "hostile" => Gfx.Danger,
        "ally" => Gfx.Good,
        "fleeing" => Gfx.Amber,
        _ => Color.White,
    };
}
