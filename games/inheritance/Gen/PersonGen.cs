namespace Inheritance;

/// <summary>
/// People start simple and gain detail as the player takes an interest:
/// level 0 — a name (someone mentioned in a rumour);
/// level 1 — a look, occupation, sheet and gear (someone standing in a room);
/// level 2 — backstory facts and ties to a faction and another person;
/// level 3 — a want or secret the director can turn into a quest.
/// </summary>
public static class PersonGen
{
    /// <summary>An occupation's typical body, reflex, mind and nerve, skill ranks, gear and cash.</summary>
    sealed record Template(int Body, int Reflex, int Mind, int Nerve, (string Skill, int Ranks)[] Skills, string[] Weapons, string[] Armor, int Money);

    static Template For(string occupation) => occupation switch
    {
        "security guard" or "enforcer" => new(45, 45, 40, 45, [("guns_smg", 3), ("guns_pistol", 2), ("brawling", 2), ("tactics", 1)], ["smg", "pistol"], ["vest", "suit"], 120),
        "cop" => new(45, 45, 40, 50, [("guns_pistol", 3), ("sword", 2), ("intimidation", 2)], ["pistol"], ["jacket"], 80),
        "ganger" => new(45, 45, 35, 45, [("knife", 2), ("guns_pistol", 2), ("brawling", 2), ("streetwise", 2)], ["knife", "holdout", "shotgun", "knuckles"], ["jacket"], 40),
        "executive" => new(35, 40, 55, 50, [("diplomacy", 3), ("savoir_faire", 3), ("guns_pistol", 1)], ["holdout"], ["suit"], 2000),
        "fixer" => new(40, 40, 50, 50, [("streetwise", 3), ("diplomacy", 2), ("merchant", 2), ("guns_pistol", 2)], ["pistol"], [], 600),
        "street doc" => new(35, 45, 50, 40, [("first_aid", 4), ("knife", 1)], [], [], 300),
        "netrunner" => new(35, 40, 50, 40, [("hacking", 3), ("electronics", 2)], ["holdout"], [], 200),
        "bartender" => new(45, 40, 40, 45, [("brawling", 2), ("streetwise", 2)], ["shotgun"], [], 150),
        "shopkeeper" => new(40, 40, 45, 40, [("merchant", 3), ("guns_pistol", 1)], ["holdout"], [], 400),
        _ => new(40, 40, 40, 40, [("streetwise", 1)], [], [], 30),
    };

    /// <summary>A name-only stub: someone the lore mentions. Gets a body (level 1) if they are ever met.</summary>
    public static Person Stub(Store s, Rng rng, string occupation, int? factionId = null)
    {
        var seed = rng.Next() | ((ulong)rng.Next() << 32);
        var thing = s.NewThing("person", Names.Person(new Rng(seed)), seed, detail: 0);
        return s.Add(new Person
        {
            Id = thing.Id,
            Occupation = occupation,
            FactionId = factionId,
            Look = Look.Generate(new Rng(seed, 7), occupation).Encode(),
            Sheet = SheetFor(For(occupation), new Rng(seed, 8), 0),
            Money = For(occupation).Money,
        });
    }

    /// <summary>Someone standing in a place, ready to talk to or fight: level 1, with their gear.</summary>
    public static Person Create(Store s, Rng rng, string occupation, string role, int placeId, float x, float y,
        int? factionId = null, int tier = 0, string stance = "calm")
    {
        var person = Stub(s, rng, occupation, factionId);
        return Embody(s, person.Id, rng, role, placeId, x, y, tier, stance);
    }

    /// <summary>Gives a stub (or anyone without a place) a body in a place: full sheet, gear, faction and feelings.</summary>
    public static Person Embody(Store s, int personId, Rng rng, string role, int placeId, float x, float y, int tier = 0, string stance = "calm")
    {
        var person = s.Person(personId);
        var seed = Seed.FromStored(s.Thing(personId).Seed);
        person = s.Put(person with
        {
            PlaceId = placeId,
            X = x,
            Y = y,
            Role = role,
            Stance = stance,
            Sheet = SheetFor(For(person.Occupation), new Rng(seed, 8), tier),
        });
        s.Put(s.Thing(personId) with { Detail = Math.Max(1, s.Thing(personId).Detail) });
        if (!Inventory.Held(s, personId).Any())
        {
            Equip(s, person, For(person.Occupation), new Rng(seed, 9));
        }
        if (person.FactionId is { } f && !s.Db.Memberships.Any(m => m.PersonId == personId && m.FactionId == f))
        {
            s.Add(new Membership
            {
                PersonId = personId,
                FactionId = f,
                Rank = tier > 1 ? "lieutenant" : "member",
            });
        }
        RelationshipGen.SeedPerson(s, person, rng.Fork("feel"));
        return person;
    }

    static Sheet SheetFor(Template t, Rng rng, int tier)
    {
        // each stat wobbles by a step either way; tougher tiers are a little stronger, faster and steadier
        var sheet = new Sheet()
            .WithStat("body", t.Body + rng.Range(-1, 2) * 5 + tier / 2 * 5)
            .WithStat("reflex", t.Reflex + rng.Range(-1, 2) * 5 + tier / 2 * 5)
            .WithStat("mind", t.Mind + rng.Range(-1, 2) * 5)
            .WithStat("nerve", t.Nerve + rng.Range(-1, 2) * 5 + tier / 2 * 5);
        foreach (var (skill, ranks) in t.Skills)
        {
            sheet = sheet.WithSkill(skill, Math.Min(Book.Current.Creation.MaxRank, ranks + tier / 2));
        }
        if (tier >= 2)
        {
            sheet = sheet.WithTrait("combat_reflexes", 1);
        }
        if (rng.Chance(0.3))
        {
            sheet = sheet.WithTrait(rng.Pick(["bad_temper", "greed", "callous", "code_of_honor", "overconfidence"]), 1);
        }
        return sheet;
    }

    static void Equip(Store s, Person p, Template t, Rng rng)
    {
        if (t.Weapons.Length > 0)
        {
            ItemGen.Give(s, p.Id, rng.Pick(t.Weapons), rng.Next(), "hand");
        }
        if (t.Armor.Length > 0)
        {
            ItemGen.Give(s, p.Id, rng.Pick(t.Armor), rng.Next(), "body");
        }
        if (rng.Chance(0.5))
        {
            ItemGen.Loot(s, rng, ["street"], rng.Range(1, 3), p.Id, "pack");
        }
    }

    /// <summary>Raises a person one detail level. Returns the new level.</summary>
    public static int Deepen(Store s, int personId)
    {
        var thing = s.Thing(personId);
        var person = s.Person(personId);
        var rng = new Rng(Entropy.SeedFor(s, personId, "deepen", thing.Detail + 1));
        switch (thing.Detail + 1)
        {
            case 1:
                break;
            case 2:
                LoreGen.Reveal(s, personId, rng, count: 2);
                if (person.FactionId is null && rng.Chance(0.5))
                {
                    var faction = s.Db.Factions.Where(f => f.Type == "gang" || f.Type == "corp").ToList();
                    if (faction.Count > 0)
                    {
                        s.Put(person with { FactionId = rng.Pick(faction).Id });
                    }
                }
                break;
            default:
                LoreGen.Reveal(s, personId, rng, count: 1);
                s.Put(s.Thing(personId) with { Importance = s.Thing(personId).Importance + 1 });
                QuestGen.Hook(s, personId, rng);
                break;
        }
        var updated = s.Thing(personId);
        s.Put(updated with { Detail = thing.Detail + 1 });
        return thing.Detail + 1;
    }
}
