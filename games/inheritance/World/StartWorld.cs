namespace Inheritance;

/// <summary>
/// The prebaked world every game starts against: the factions, the crash site, the Ninth Ward market street,
/// the ruins of the family tower, the bar where Mother the fixer drinks, and one pawn shop with a back door.
/// The Baker tool runs <see cref="Bake()"/> and writes assets/world/start.json; a new game copies that file and
/// then <see cref="Setup"/> adds the player. Everything past these places is generated lazily.
/// </summary>
public static class StartWorld
{
    const string CrashSite = """
        ############################
        #..........,,,,,...........#
        #.........,,,,,,,..........#
        #..#.....,,,,,,,,,.....##..#
        #..#......,,,,,,,..........#
        #..........................#
        #.....##...................#
        #.....##..........#........#
        #..................#.......#
        #..........................#
        #...~~~....................#
        #...~~~~...........##......#
        #..........................#
        #..........................#
        #..........................#
        ############################
        """;

    const string Ruins = """
        ########################
        #W##W##W##W##W##W##W##W#
        #......,,,,,,,,........#
        #..#...,,,,,,,,...#....#
        #......,,,,,,,,........#
        #......,,..,,,,....##..#
        #..##..,,,,,,,,........#
        #......,,,,,,,,........#
        #......,,,,,,,,..#.....#
        #..........,,,.........#
        #......................#
        #......................#
        ########################
        """;

    /// <summary>Builds the starting world in memory; the Baker writes it out as assets/world/start.json.</summary>
    public static Store Bake()
    {
        var store = new Store(new SaveData { Version = Store.CurrentVersion });
        Bake(store);
        return store;
    }

    public static void Bake(Store s)
    {
        s.Add(new GameState());
        s.Add(new DirectorState());
        foreach (var sink in Entropy.Sinks)
        {
            s.Add(new Sink { Name = sink });
        }
        var rng = new Rng(Seed.Of("inheritance", "prebake"));

        var parent = FactionGen.Create(s, rng.Fork("parent"), "corp", "parent", "Aurum Holdings", "finance");
        var attacker = FactionGen.Create(s, rng.Fork("attacker"), "corp", "attacker", "Vanta Dynamics", "arms");
        FactionGen.Create(s, rng.Fork("rival"), "corp", "rival", "Helix Biotech", "biotech");
        FactionGen.Create(s, rng.Fork("gang"), "gang", "neutral", "The Rust Jackals");
        FactionGen.Create(s, rng.Fork("police"), "police", "neutral");
        s.Put(s.Faction(parent.Id) with { Destroyed = true });
        s.Put(s.Game with
        {
            ParentCorpId = parent.Id,
            AttackerCorpId = attacker.Id,
        });

        var crash = Handmade(s, "Crash Site", "ruin", CrashSite, "Ninth Ward", 0.9f);
        LocationGen.AddProp(s, crash, 13, 5, "wreck");
        LocationGen.AddProp(s, crash, 14, 5, "fire");
        LocationGen.AddProp(s, crash, 11, 4, "debris");
        LocationGen.AddProp(s, crash, 16, 7, "debris");
        LocationGen.AddProp(s, crash, 9, 8, "fire");
        LocationGen.AddProp(s, crash, 22, 12, "barrel");
        LocationGen.AddProp(s, crash, 3, 13, "crate");
        crash = LocationGen.AddExit(s, crash, "sewer", rng.Fork("crash-grate"), "grate");

        var street = LocationGen.Build(s, LocationGen.Templates["street"], "Ninth Ward Market", rng.Fork("street"), null, "Ninth Ward");
        foreach (var (kind, count) in LocationGen.Templates["street"].Props)
        {
            for (var i = 0; i < count; i++)
            {
                var free = LocationGen.FreeTiles(s, street);
                var (x, y) = rng.Pick(free);
                LocationGen.AddProp(s, street, x, kind == "sign" ? 2 : y, kind);
            }
        }
        if (!s.Db.Exits.Any(e => e.FromId == street.Id && e.Template == "bar"))
        {
            street = LocationGen.AddExit(s, street, "bar", rng.Fork("bar-door"), "door");
        }
        if (!s.Db.Exits.Any(e => e.FromId == street.Id && e.Template == "plaza"))
        {
            street = LocationGen.AddExit(s, street, "plaza", rng.Fork("uptown"), "street");
        }
        (crash, street) = Connect(s, crash, street, "street", "street", rng.Fork("link1"));
        var ruins = Handmade(s, "Aurum Tower Ruins", "ruin", Ruins, "Ninth Ward", 1f);
        (street, ruins) = Connect(s, street, ruins, "gate", "gate", rng.Fork("link2"));
        foreach (var (x, y, kind) in new[] { (5, 4, "debris"), (12, 6, "fire"), (16, 9, "debris"), (20, 3, "safe"), (3, 9, "crate"), (9, 2, "terminal"), (14, 10, "debris") })
        {
            LocationGen.AddProp(s, ruins, x, y, kind);
        }

        // people on the market street
        for (var i = 0; i < 3; i++)
        {
            var (x, y) = rng.Pick(LocationGen.FreeTiles(s, street));
            PersonGen.Create(s, rng.Fork("passer", i), rng.Pick(["courier", "cook", "dealer", "preacher"]), "npc", street.Id, x + 0.5f, y + 0.5f);
        }

        // the bar, with Mother the fixer, and a shop with a back door
        var bar = LocationGen.Enter(s, s.Db.Exits.First(e => e.FromId == street.Id && e.Template == "bar"));
        var (fx, fy) = rng.Pick(LocationGen.FreeTiles(s, bar));
        var mother = PersonGen.Create(s, rng.Fork("mother"), "fixer", "npc", bar.Id, fx + 0.5f, fy + 0.5f);
        s.Put(s.Thing(mother.Id) with
        {
            Name = "Mother",
            Importance = 2,
            Known = true,
        });
        s.Put(s.Person(mother.Id) with { Look = new Look(3, 0, 0, 6, 4, 3, 0).Encode() });
        var shopExit = s.Db.Exits.FirstOrDefault(e => e.FromId == street.Id && e.Template == "shop");
        if (shopExit is not null)
        {
            LocationGen.Enter(s, shopExit);
        }

        Lore(s, parent, attacker, mother, crash, ruins);
        s.Put(s.Game with
        {
            PlaceId = crash.Id,
            StartPlaceId = crash.Id,
        });
    }

    static Place Handmade(Store s, string name, string biome, string map, string district, float wear)
    {
        var rows = map.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var thing = s.NewThing("place", name, Seed.Of(name), detail: 1, known: true);
        return s.Add(new Place
        {
            Id = thing.Id,
            Template = "ruin",
            Biome = biome,
            Width = rows[0].Length,
            Height = rows.Length,
            Tiles = string.Concat(rows),
            District = district,
            Wear = wear,
        });
    }

    /// <summary>Joins two places with a pair of exits that already know where they lead. Returns both places with their new doors: the old copies are stale.</summary>
    static (Place A, Place B) Connect(Store s, Place a, Place b, string kindA, string kindB, Rng rng)
    {
        a = LocationGen.AddExit(s, a, b.Template, rng.Fork("a"), kindA);
        b = LocationGen.AddExit(s, b, a.Template, rng.Fork("b"), kindB);
        var ea = s.Db.Exits.Where(e => e.FromId == a.Id).OrderByDescending(e => e.Id).First();
        var eb = s.Db.Exits.Where(e => e.FromId == b.Id).OrderByDescending(e => e.Id).First();
        var arriveB = LocationGen.Arrival(b, eb.X, eb.Y);
        var arriveA = LocationGen.Arrival(a, ea.X, ea.Y);
        s.Put(ea with
        {
            ToId = b.Id,
            Label = s.NameOf(b.Id),
            ToX = arriveB.X,
            ToY = arriveB.Y,
        });
        s.Put(eb with
        {
            ToId = a.Id,
            Label = s.NameOf(a.Id),
            ToX = arriveA.X,
            ToY = arriveA.Y,
        });
        return (a, b);
    }

    static void Lore(Store s, Faction parent, Faction attacker, Person mother, Place crash, Place ruins)
    {
        void Fact(int subject, string text, int? obj = null, bool revealed = true) => s.Add(new Fact
        {
            SubjectId = subject,
            Predicate = "history",
            ObjectId = obj,
            Text = text,
            Revealed = revealed,
        });
        Fact(parent.Id, "Aurum Holdings was the oldest money in the city: banks, debt, and the debts of governments.");
        Fact(parent.Id, $"Last night {s.NameOf(attacker.Id)} gunships levelled Aurum Tower in eleven minutes.", attacker.Id);
        Fact(attacker.Id, $"{s.NameOf(attacker.Id)} builds weapons, and lately it has been using them itself.");
        Fact(attacker.Id, $"Its chairman, {s.NameOf(attacker.LeaderId)}, owed Aurum more than Vanta was worth.", attacker.LeaderId);
        Fact(mother.Id, "Mother brokered deals for Aurum for twenty years, off the books. She knew your family.", parent.Id);
        Fact(crash.Id, "Your air car came down here, in a dead lot in the Ninth Ward, still burning.");
        Fact(ruins.Id, "What is left of Aurum Tower: forty floors of glass and steel folded into the street.", parent.Id);
        s.Put(s.Thing(attacker.Id) with
        {
            Known = true,
            Importance = 3,
        });
        s.Put(s.Thing(parent.Id) with { Known = true });
        if (attacker.LeaderId is { } leader)
        {
            s.Put(s.Thing(leader) with
            {
                Known = true,
                Importance = 3,
            });
        }
    }
}
