namespace Inheritance;

/// <summary>Quest progress: goals are checked against the save (is the target dead, is the item in the player's hands...).</summary>
public static class Quests
{
    public static List<Quest> Active(Store s) => [.. s.Db.Quests.Where(q => q.State == "active").OrderBy(q => q.Id)];

    public static List<Quest> OfferedBy(Store s, int personId) => [.. s.Db.Quests.Where(q => q.GiverId == personId && q.State == "offered")];

    public static void Accept(Store s, Quest quest) => s.Put(quest with { State = "active" });

    /// <summary>Checks every active quest whose goal can be seen from the save, completing those that are done.
    /// Returns the quests that just completed.</summary>
    public static List<Quest> Check(Store s)
    {
        var player = s.Game.PlayerId;
        var done = new List<Quest>();
        foreach (var q in Active(s))
        {
            var complete = q.Goal switch
            {
                "kill" => q.TargetId is { } t && Out(s.Person(t)),
                "fetch" => q.TargetId is { } i && s.Db.Items.Any(x => x.Id == i && x.HolderId == player),
                "visit" => q.TargetId == s.Game.PlaceId,
                _ => false,
            };
            if (complete)
            {
                done.Add(Complete(s, q));
            }
        }
        return done;
    }

    /// <summary>Dead, or down and out: their injuries are at least their hit points.</summary>
    public static bool Out(Person p) => !p.Alive || (p.PlaceId is not null && p.Injury >= p.Sheet.Value(Book.Current, "hp"));

    /// <summary>
    /// Called when someone escapes a fight. A quest target who gets away goes to ground in another place like the one
    /// they fled from, so the hunt goes on instead of the quest losing its target. Anything a quest wants falls from
    /// their hands as they run.
    /// </summary>
    public static void Escaped(Store s, int personId, int fromPlaceId, float x, float y)
    {
        var wanted = s.Db.Quests.Where(q => q.State is "offered" or "active" && q.TargetId is not null).Select(q => q.TargetId!.Value).ToHashSet();
        foreach (var item in Inventory.Held(s, personId).Where(i => wanted.Contains(i.Id)).ToList())
        {
            s.Put(item with
            {
                HolderId = fromPlaceId,
                Slot = "ground",
                GX = (int)x,
                GY = (int)y,
                Rotated = false,
            });
        }
        var template = s.Place(fromPlaceId).Template;
        foreach (var quest in s.Db.Quests.Where(q => q.TargetId == personId && q.State is "offered" or "active").ToList())
        {
            s.Put(quest with { Pending = template });
            QuestGen.EnsureRoute(s, template);
        }
    }

    /// <summary>
    /// Called when the player talks to someone: completes "talk" quests aimed at them. Side quests only need a word;
    /// the revenge plot's need them convinced (a social contest won).
    /// </summary>
    public static List<Quest> Talked(Store s, int personId, bool convinced = false) =>
        [.. Active(s).Where(q => q.Goal == "talk" && q.TargetId == personId && (q.Vector == "" || convinced)).Select(q => Complete(s, q))];

    /// <summary>Called when a terminal is hacked: completes "hack" quests aimed at it.</summary>
    public static List<Quest> Hacked(Store s, int thingId) =>
        [.. Active(s).Where(q => q.Goal == "hack" && q.TargetId == thingId).Select(q => Complete(s, q))];

    /// <summary>Hands a quest item to its giver ("deliver" goals, or returning a fetched item).</summary>
    public static Quest? Deliver(Store s, Quest q)
    {
        if (q.TargetId is not { } itemId || q.GiverId is not { } giver)
        {
            return null;
        }
        var item = s.Db.Items.SingleOrDefault(i => i.Id == itemId && i.HolderId == s.Game.PlayerId);
        if (item is null)
        {
            return null;
        }
        s.Put(item with
        {
            HolderId = giver,
            Slot = "pack",
        });
        return Complete(s, q);
    }

    static Quest Complete(Store s, Quest q)
    {
        var player = s.Person(s.Game.PlayerId);
        s.Put(player with { Money = player.Money + q.Reward });
        if (q.GiverId is { } giver)
        {
            Emotions.Push(s, giver, player.Id, Feeling.Trust, 3);
            Emotions.Push(s, giver, player.Id, Feeling.Joy, 2);
        }
        s.Add(new WorldEvent
        {
            Kind = "quest",
            ActorId = player.Id,
            TargetId = q.Id,
            PlaceId = s.Game.PlaceId,
            At = s.Clock,
            Text = $"Completed: {q.Title}",
        });
        return s.Put(q with { State = "done" });
    }
}
