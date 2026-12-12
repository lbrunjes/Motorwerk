namespace Inheritance;

/// <summary>Seeds the first emotions a new person has: towards the player (from their faction's stance) and
/// sometimes towards another person (a debt, a grudge, a friendship), which becomes lore too.</summary>
public static class RelationshipGen
{
    public static void SeedPerson(Store s, Person person, Rng rng)
    {
        var game = s.Game;
        if (game.PlayerId == 0 || person.Role is "player" or "drone")
        {
            return;
        }
        var player = game.PlayerId;
        var faction = person.FactionId is { } f ? s.Db.Factions.SingleOrDefault(x => x.Id == f) : null;
        switch (faction?.Role)
        {
            case "attacker":
                Emotions.Push(s, person.Id, player, Feeling.Disgust, rng.Range(2f, 5f));
                Emotions.Push(s, person.Id, player, Feeling.Anger, rng.Range(1f, 4f));
                break;
            case "parent":
                Emotions.Push(s, person.Id, player, Feeling.Trust, rng.Range(2f, 4f));
                Emotions.Push(s, person.Id, player, Feeling.Sadness, rng.Range(1f, 3f));
                break;
            default:
                var mood = rng.Pick([Feeling.Joy, Feeling.Trust, Feeling.Fear, Feeling.Disgust, Feeling.Anticipation, Feeling.Anger]);
                Emotions.Push(s, person.Id, player, mood, rng.Range(0.5f, 2.5f));
                break;
        }
        if (person.Stance == "hostile")
        {
            Emotions.Push(s, person.Id, player, Feeling.Anger, 8);
        }
    }

    /// <summary>Links two people with a feeling and the fact that explains it.</summary>
    public static void Bond(Store s, int a, int b, Rng rng)
    {
        var (kind, text) = rng.Range(0, 4) switch
        {
            0 => (Feeling.Fear, $"{s.NameOf(a)} owes {s.NameOf(b)} money."),
            1 => (Feeling.Trust, $"{s.NameOf(a)} and {s.NameOf(b)} grew up on the same block."),
            2 => (Feeling.Anger, $"{s.NameOf(a)} blames {s.NameOf(b)} for a deal that went bad."),
            _ => (Feeling.Joy, $"{s.NameOf(a)} is quietly in love with {s.NameOf(b)}."),
        };
        Emotions.Push(s, a, b, kind, rng.Range(2f, 5f));
        s.Add(new Fact
        {
            SubjectId = a,
            Predicate = "bond",
            ObjectId = b,
            Text = text,
            At = s.Clock,
        });
    }
}
