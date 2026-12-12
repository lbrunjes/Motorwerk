namespace Inheritance;

/// <summary>
/// Backstory for anything. Asking about an item, a place, a person or a faction adds one or more facts that link
/// it to other things: an existing person or faction, or a new stub that can itself be explored later. As a
/// thing's importance rises, its facts lean towards the corporation that destroyed the player's family.
/// </summary>
public static class LoreGen
{
    public static List<Fact> Reveal(Store s, int thingId, Rng rng, int count = 1)
    {
        var thing = s.Thing(thingId);
        var facts = new List<Fact>();
        for (var i = 0; i < count; i++)
        {
            var (text, linked) = Compose(s, thing, rng.Fork("fact", i));
            if (facts.Any(f => f.Text == text) || s.Db.Facts.Any(f => f.SubjectId == thingId && f.Text == text))
            {
                continue;
            }
            facts.Add(s.Add(new Fact
            {
                SubjectId = thingId,
                Predicate = thing.Kind == "person" ? "past" : "origin",
                ObjectId = linked,
                Text = text,
                Revealed = true,
                At = s.Clock,
            }));
            if (linked is { } id)
            {
                s.Put(s.Thing(id) with { Known = true });
            }
        }
        s.Put(s.Thing(thingId) with
        {
            Detail = s.Thing(thingId).Detail + (thing.Kind == "person" ? 0 : 1),
            Known = true,
        });
        return facts;
    }

    static (string Text, int? Linked) Compose(Store s, Thing thing, Rng rng)
    {
        var game = s.Game;
        // the more important the thing, the more likely its story touches the attacker
        var leadChance = 0.15 + 0.2 * thing.Importance;
        var corp = rng.Chance(leadChance) ? s.Db.Factions.SingleOrDefault(f => f.Id == game.AttackerCorpId) : RandomFaction(s, rng, "corp");
        var gang = RandomFaction(s, rng, "gang");
        var someone = SomeoneFor(s, rng, corp);
        var vars = new Dictionary<string, string>
        {
            ["corp"] = corp is null ? "a dead corporation" : s.NameOf(corp.Id),
            ["gang"] = gang is null ? "the local crews" : s.NameOf(gang.Id),
            ["someone"] = s.NameOf(someone.Id),
            ["initials"] = Names.Initials(rng),
            ["place"] = "the market",
        };
        var rule = thing.Kind switch
        {
            "item" or "prop" => "#origin_item#",
            "place" => "#origin_place#",
            "person" => "#origin_person#",
            _ => "#origin_place#",
        };
        var text = Book.Current.Text.Expand(rule, rng, vars);
        var linked = text.Contains(vars["someone"]) ? someone.Id : text.Contains(vars["corp"]) ? corp?.Id : text.Contains(vars["gang"]) ? gang?.Id : null;
        return (text, linked);
    }

    static Faction? RandomFaction(Store s, Rng rng, string type)
    {
        var list = s.Db.Factions.Where(f => f.Type == type).OrderBy(f => f.Id).ToList();
        return list.Count == 0 ? null : rng.Pick(list);
    }

    /// <summary>An existing person tied to the corp, or a fresh stub for the story to point at.</summary>
    static Person SomeoneFor(Store s, Rng rng, Faction? corp)
    {
        var known = s.Db.People.Where(p => p.Role == "npc" || p.Role == "shopkeeper").OrderBy(p => p.Id).Take(40).ToList();
        if (known.Count > 4 && rng.Chance(0.5))
        {
            return rng.Pick(known);
        }
        return PersonGen.Stub(s, rng, rng.Pick(["fixer", "courier", "executive", "netrunner", "ganger", "journalist"]), corp?.Id);
    }

    public static List<Fact> Known(Store s, int thingId) => [.. s.Db.Facts.Where(f => f.SubjectId == thingId && f.Revealed).OrderBy(f => f.Id)];
}
