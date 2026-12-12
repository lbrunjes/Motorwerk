namespace Inheritance;

/// <summary>What character creation produced.</summary>
public sealed record Hero(string Name, Sheet Sheet, Look Look, IReadOnlyList<string> Loadout);

/// <summary>Puts the player and their surviving drones into a fresh copy of the prebaked world.</summary>
public static class Setup
{
    public sealed record DroneModel(string Model, string Name, Sheet Sheet, string Weapon);

    /// <summary>Drones: chassis (body), servos (reflex) and brain (mind). They don't panic (nerve 60).</summary>
    public static readonly DroneModel[] Drones =
    [
        new("hover", "Valet", new Sheet().WithStat("body", 30).WithStat("reflex", 50).WithStat("mind", 35).WithStat("nerve", 60).WithSkill("beam", 3).WithSkill("observation", 3), "laser"),
        new("crawler", "Bulldog", new Sheet().WithStat("body", 55).WithStat("reflex", 40).WithStat("mind", 25).WithStat("nerve", 60).WithSkill("guns_smg", 3).WithTrait("dermal", 2), "smg"),
        new("quad", "Kestrel", new Sheet().WithStat("body", 40).WithStat("reflex", 50).WithStat("mind", 30).WithStat("nerve", 60).WithSkill("knife", 3).WithSkill("guns_pistol", 2), "pistol"),
        new("hover", "Magpie", new Sheet().WithStat("body", 30).WithStat("reflex", 55).WithStat("mind", 35).WithStat("nerve", 60).WithSkill("beam", 3), "laser"),
    ];

    public static int Budget(Sheet sheet, Tuning tuning) => tuning.BaseBudget + sheet.Trait("wealth") * tuning.BudgetPerWealth;

    public static Person Begin(Store s, Hero hero, long worldSeed, Tuning tuning)
    {
        var game = s.Game;
        s.Put(game with
        {
            WorldSeed = worldSeed,
            Phase = "cutscene",
            Clock = 0,
        });
        var seed = Seed.Of(worldSeed, "player");
        var thing = s.NewThing("person", hero.Name, seed, detail: 3, known: true);
        var spent = hero.Loadout.Sum(id => Book.Current.Items[id].Cost);
        var player = s.Add(new Person
        {
            Id = thing.Id,
            PlaceId = game.StartPlaceId,
            X = 12.5f,
            Y = 7.5f,
            Occupation = "heir",
            Role = "player",
            Look = hero.Look.Encode(),
            Sheet = hero.Sheet,
            Money = Math.Max(0, Budget(hero.Sheet, tuning) - spent),
            Stance = "ally",
        });
        s.Put(s.Game with
        {
            PlayerId = player.Id,
            PlaceId = game.StartPlaceId,
        });
        var rng = new Rng(seed);
        foreach (var id in hero.Loadout)
        {
            var def = Book.Current.Items[id];
            var slot = Inventory.EquipSlotFor(def);
            var item = ItemGen.Create(s, id, rng.Next(), player.Id, "pack");
            if (slot is not null && !Inventory.Held(s, player.Id, slot).Any())
            {
                Inventory.Equip(s, player.Id, item, slot);
            }
            else
            {
                Inventory.Stow(s, item, player.Id);
            }
        }
        ItemGen.Give(s, player.Id, "ring", rng.Next());

        var drones = Math.Min(Drones.Length, 2 + hero.Sheet.Trait("ally_drone"));
        for (var i = 0; i < drones; i++)
        {
            var model = Drones[i];
            var dthing = s.NewThing("person", model.Name, rng.Next(), detail: 2, known: true);
            var drone = s.Add(new Person
            {
                Id = dthing.Id,
                PlaceId = game.StartPlaceId,
                X = 11.5f + i,
                Y = 8.5f,
                Occupation = "drone",
                Role = "drone",
                Model = model.Model,
                Sheet = model.Sheet,
                Stance = "ally",
            });
            ItemGen.Give(s, drone.Id, model.Weapon, rng.Next(), "hand");
            Emotions.Push(s, drone.Id, player.Id, Feeling.Trust, 10);
            s.Add(new Fact
            {
                SubjectId = drone.Id,
                Predicate = "history",
                ObjectId = player.Id,
                Text = $"{model.Name} has served your family since before you could walk.",
                Revealed = true,
            });
        }

        foreach (var trait in hero.Sheet.Traits)
        {
            if (Book.Current.Traits.TryGetValue(trait.Id, out var def) && def.Sink is { } sink)
            {
                Entropy.Record(s, sink, 1, $"trait {trait.Id}");
            }
        }

        // everyone already in the world now has feelings about the heir
        var feelRng = new Rng(Seed.Of(worldSeed, "feelings"));
        foreach (var person in s.Db.People.Where(p => p.PlaceId != null && p.Role != "player" && p.Role != "drone").ToList())
        {
            RelationshipGen.SeedPerson(s, person, feelRng.Fork(person.Id));
        }
        var mother = s.Db.Things.FirstOrDefault(t => t.Name == "Mother");
        if (mother is not null)
        {
            Emotions.Push(s, mother.Id, player.Id, Feeling.Trust, 3 + 2 * hero.Sheet.Trait("contacts"));
            Emotions.Push(s, mother.Id, player.Id, Feeling.Sadness, 2);
        }
        s.Add(new Fact
        {
            SubjectId = player.Id,
            Predicate = "history",
            ObjectId = s.Game.ParentCorpId,
            Text = $"{hero.Name} was the heir to Aurum Holdings, until last night.",
            Revealed = true,
        });
        return player;
    }

    /// <summary>Called when the cutscene ends: the game proper begins at the crash site.</summary>
    public static void Start(Store s) => s.Put(s.Game with { Phase = "playing" });
}
