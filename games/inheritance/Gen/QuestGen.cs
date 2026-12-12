namespace Inheritance;

/// <summary>
/// Quests: side work from people the player got to know, and the staged revenge vectors the director offers.
/// A quest's target usually doesn't exist anywhere yet: it waits (Pending) for the next place of the right kind
/// to be generated, and the route there is guaranteed by adding an unexplored exit if none leads that way.
/// </summary>
public static class QuestGen
{
    /// <summary>The template that leads to each template, for building a route to a pending target.</summary>
    public static string? ParentTemplate(string template) => template switch
    {
        "hideout" => "sewer",
        "sewer" => "alley",
        "roof" => "alley",
        "backyard" => "shop",
        "apartment" => "bar",
        "corp_floor" => "corp_lobby",
        "corp_lobby" => "plaza",
        "plaza" => "street",
        "alley" => "street",
        _ => null,
    };

    /// <summary>A side quest from someone the player has got to know (detail level 3).</summary>
    public static Quest? Hook(Store s, int giverId, Rng rng)
    {
        if (s.Db.Quests.Any(q => q.GiverId == giverId && (q.State == "offered" || q.State == "active")))
        {
            return null;
        }
        var giver = s.NameOf(giverId);
        return rng.Range(0, 3) switch
        {
            0 => Fetch(s, rng, giverId, rng.Pick(["ring", "photo", "idol", "shard"]), rng.Pick(["alley", "sewer", "roof", "backyard"]),
                $"{giver}'s keepsake", $"{giver} lost something precious. It should turn up somewhere in the back streets.", 300, ""),
            1 => Kill(s, rng, giverId, "ganger", rng.Pick(["alley", "sewer", "hideout"]),
                $"A debt for {giver}", $"Someone has been leaning on {giver}. Make them stop, permanently.", 500, ""),
            _ => Talk(s, rng, giverId, $"A message from {giver}", $"Find someone {giver} knows and pass on a warning.", 150, ""),
        };
    }

    public static Quest Kill(Store s, Rng rng, int? giverId, string occupation, string pending, string title, string desc, int reward, string vector, int stage = 0, int tier = 1)
    {
        var faction = vector == "" ? FactionGen.Gang(s)?.Id : s.Game.AttackerCorpId;
        var target = PersonGen.Stub(s, rng, occupation, faction);
        s.Put(target with { Role = tier >= 3 ? "boss" : "squad" });
        s.Put(s.Thing(target.Id) with { Known = true, Importance = 1 + tier });
        return Offer(s, new Quest
        {
            Template = "kill",
            Goal = "kill",
            GiverId = giverId,
            TargetId = target.Id,
            Pending = pending,
            Title = title,
            Description = desc.Replace("{target}", s.NameOf(target.Id)),
            Reward = reward,
            Vector = vector,
            Stage = stage,
        });
    }

    public static Quest Fetch(Store s, Rng rng, int? giverId, string defId, string pending, string title, string desc, int reward, string vector, int stage = 0, string goal = "fetch")
    {
        var item = ItemGen.Create(s, defId, rng.Next(), holderId: null, slot: "pending");
        s.Put(s.Thing(item.Id) with { Importance = 2 });
        return Offer(s, new Quest
        {
            Template = goal,
            Goal = goal,
            GiverId = giverId,
            TargetId = item.Id,
            Pending = pending,
            Title = title,
            Description = desc,
            Reward = reward,
            Vector = vector,
            Stage = stage,
        });
    }

    public static Quest Talk(Store s, Rng rng, int? giverId, string title, string desc, int reward, string vector, int stage = 0, string pending = "", int? targetId = null)
    {
        var target = targetId ?? s.Db.People.Where(p => p.Alive && p.PlaceId != null && (p.Role == "npc" || p.Role == "shopkeeper") && p.Id != giverId)
            .OrderBy(p => p.Id).AsEnumerable().Select(p => (int?)p.Id).DefaultIfEmpty(null).ElementAtOrDefault(rng.Range(0, 6));
        if (target is null || pending != "")
        {
            var stub = PersonGen.Stub(s, rng, "journalist");
            target = stub.Id;
            pending = pending == "" ? "apartment" : pending;
        }
        s.Put(s.Thing(target.Value) with { Known = true });
        return Offer(s, new Quest
        {
            Template = "talk",
            Goal = "talk",
            GiverId = giverId,
            TargetId = target,
            Pending = pending,
            Title = title,
            Description = desc + $" ({s.NameOf(target)})",
            Reward = reward,
            Vector = vector,
            Stage = stage,
        });
    }

    public static Quest Hack(Store s, Rng rng, int? giverId, string pending, string title, string desc, int reward, string vector, int stage)
    {
        var terminal = s.NewThing("prop", "Secure Terminal", rng.Next(), detail: 1, known: true);
        return Offer(s, new Quest
        {
            Template = "hack",
            Goal = "hack",
            GiverId = giverId,
            TargetId = terminal.Id,
            Pending = pending,
            Title = title,
            Description = desc,
            Reward = reward,
            Vector = vector,
            Stage = stage,
        });
    }

    static Quest Offer(Store s, Quest quest)
    {
        var thing = s.NewThing("quest", quest.Title, Seed.Of(quest.Title, quest.TargetId), detail: 1, known: true);
        var stored = s.Add(quest with { Id = thing.Id });
        if (stored.Pending != "")
        {
            EnsureRoute(s, stored.Pending);
        }
        return stored;
    }

    /// <summary>Makes sure some unexplored exit leads (eventually) to a place of this template.</summary>
    public static void EnsureRoute(Store s, string template)
    {
        if (s.Db.Exits.Any(e => e.ToId == null && e.Template == template))
        {
            return;
        }
        if (ParentTemplate(template) is not { } parent)
        {
            return;
        }
        var host = s.Db.Places.Where(p => p.Template == parent).OrderBy(p => p.Id).FirstOrDefault();
        if (host is null)
        {
            EnsureRoute(s, parent);
            return;
        }
        LocationGen.AddExit(s, host, template, new Rng(Seed.Of(host.Id, template, "route")));
    }
}
