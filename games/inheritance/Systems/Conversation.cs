namespace Inheritance;

/// <summary>A line of the conversation menu: an id the scene sends back, and what the player sees.</summary>
public sealed record Topic(string Id, string Label);

/// <summary>What happened when a topic was chosen.</summary>
public sealed record Reply(string Text, bool Close = false, string? Open = null, bool Hostile = false);

/// <summary>
/// Talking to people. Every topic is driven by the save: what they feel about the player (their emotion stack),
/// what the player knows about (Things marked Known, which "ask about" can deepen with lore), and any quests.
/// Social skills are contests against the other person's stat; every outcome pushes new emotions and records an entropy choice.
/// </summary>
public static class Conversation
{
    public static string Greeting(Store s, Person person)
    {
        var player = s.Game.PlayerId;
        var attitude = Emotions.Attitude(s, person.Id, player) + Shop.TraitReaction(s.Person(player).Sheet, person);
        var rng = new Rng(Seed.Of(person.Id, (int)(s.Clock / 30)));
        var rule = attitude >= 2 ? "#greet_friendly#" : attitude <= -3 ? "#greet_hostile#" : "#greet_neutral#";
        return Book.Current.Text.Expand(rule, rng);
    }

    public static List<Topic> Topics(Store s, Person person)
    {
        var topics = new List<Topic> { new("who", "Who are you?") };
        var player = s.Game.PlayerId;
        foreach (var q in Quests.OfferedBy(s, person.Id))
        {
            topics.Add(new($"accept:{q.Id}", $"[Work] {q.Title}"));
        }
        foreach (var q in s.Db.Quests.Where(q => q.GiverId == person.Id && q.State == "active" && (q.Goal == "deliver" || q.Goal == "fetch")).ToList())
        {
            if (q.TargetId is { } item && s.Db.Items.Any(i => i.Id == item && i.HolderId == player))
            {
                topics.Add(new($"deliver:{q.Id}", $"Hand over the {s.NameOf(item)}"));
            }
        }
        if (person.Role == "shopkeeper")
        {
            topics.Add(new("trade", "Let's trade."));
        }
        if (person.Occupation == "street doc")
        {
            topics.Add(new("heal", "Patch me up (200¢)"));
        }
        topics.Add(new("ask", "Ask about..."));
        topics.Add(new("rumour", "Heard anything?"));
        topics.Add(new("work", "Got any work?"));
        topics.Add(new("persuade", "[Diplomacy] Win them over"));
        topics.Add(new("fasttalk", "[Fast-Talk] Spin a story for cash"));
        topics.Add(new("intimidate", "[Intimidation] Lean on them"));
        topics.Add(new("bribe", "Slip them 100¢"));
        topics.Add(new("attack", "[Attack]"));
        topics.Add(new("leave", "Leave"));
        return topics;
    }

    /// <summary>Things the player could ask about: people, places, factions and items they know of, most important first.</summary>
    public static List<Thing> Askable(Store s, Person person) =>
        [.. s.Db.Things.Where(t => t.Known && t.Id != person.Id && t.Id != s.Game.PlayerId && (t.Kind == "person" || t.Kind == "place" || t.Kind == "faction" || t.Kind == "item"))
            .OrderByDescending(t => t.Importance).ThenByDescending(t => t.Interest).ThenByDescending(t => t.Id).Take(10)];

    public static Reply Choose(Store s, Person person, string topic, Dice dice)
    {
        var playerId = s.Game.PlayerId;
        var player = s.Person(playerId);
        var book = Book.Current;
        var rng = new Rng(Seed.Of(person.Id, topic, s.Db.Choices.Count()));
        var attitude = Emotions.Attitude(s, person.Id, playerId) + Shop.TraitReaction(player.Sheet, person);
        var name = s.NameOf(person.Id);
        Quests.Talked(s, person.Id);

        if (topic.StartsWith("ask:"))
        {
            var about = int.Parse(topic[4..]);
            var fear = Emotions.Current(s, person.Id, playerId)[Feeling.Fear];
            if (attitude < -3 && fear < 3)
            {
                return new(book.Text.Expand("#refuse#", rng));
            }
            Interest.Touch(s, about);
            Interest.Touch(s, person.Id);
            var facts = LoreGen.Reveal(s, about, new Rng(Entropy.SeedFor(s, "ask", person.Id, about)));
            var known = facts.Count > 0 ? facts : LoreGen.Known(s, about).TakeLast(1).ToList();
            return new(known.Count == 0 ? "Never heard of it." : string.Join(" ", known.Select(f => f.Text)));
        }
        if (topic.StartsWith("accept:"))
        {
            var acceptId = int.Parse(topic[7..]);
            var q = s.Db.Quests.Single(x => x.Id == acceptId);
            Quests.Accept(s, q);
            Emotions.Push(s, person.Id, playerId, Feeling.Anticipation, 2);
            return new($"\"{q.Description}\"  (Quest accepted: {q.Title})");
        }
        if (topic.StartsWith("deliver:"))
        {
            var deliverId = int.Parse(topic[8..]);
            var q = s.Db.Quests.Single(x => x.Id == deliverId);
            return Quests.Deliver(s, q) is { } done ? new($"{book.Text.Expand("#thanks#", rng)} (Completed: {done.Title})") : new("You don't have it.");
        }

        switch (topic)
        {
            case "who":
                Interest.Touch(s, person.Id, 1);
                var facts = LoreGen.Known(s, person.Id);
                var mood = Emotions.Describe(Emotions.Current(s, person.Id, playerId));
                var intro = $"\"{s.NameOf(person.Id)}. I'm {Article(person.Occupation)}.\" They seem {mood}.";
                return new(facts.Count == 0 ? intro : $"{intro} {facts[^1].Text}");
            case "rumour":
                Interest.Touch(s, person.Id);
                return new(Director.Rumour(s, rng));
            case "work":
                Interest.Touch(s, person.Id, 2);
                var hook = Quests.OfferedBy(s, person.Id).FirstOrDefault()
                    ?? (s.Thing(person.Id).Detail >= 2 && attitude >= 0 ? QuestGen.Hook(s, person.Id, rng) : null);
                return hook is null
                    ? new(attitude < 0 ? "Not for you." : "Nothing right now. Come back when I know you better.")
                    : new($"\"{hook.Description}\" (Offered: {hook.Title})");
            case "trade":
                return new("", Open: "trade");
            case "heal":
                if (player.Money < 200)
                {
                    return new("\"Credits first, sweetheart.\"");
                }
                s.Put(player with
                {
                    Money = player.Money - 200,
                    Injury = 0,
                });
                Emotions.Push(s, person.Id, playerId, Feeling.Joy, 1);
                return new("They staple, glue and inject until you feel almost human. (Fully healed.)");
            case "persuade":
                return Social(s, person, "diplomacy", "nerve", Feeling.Trust, 2.5f, "charm", dice, rng);
            case "fasttalk":
                var r = Social(s, person, "fast_talk", "mind", Feeling.Surprise, 1, "charm", dice, rng);
                if (!r.Text.StartsWith('✗'))
                {
                    var take = Math.Min(person.Money, 50 + dice.Range(0, 100));
                    s.Put(s.Person(person.Id) with { Money = person.Money - take });
                    s.Put(s.Person(playerId) with { Money = s.Person(playerId).Money + take });
                    Entropy.Record(s, "greed", 1, "fast-talked money");
                    return new($"{r.Text} They hand over {take}¢.");
                }
                return r;
            case "intimidate":
                Entropy.Record(s, "violence", 0.5f, "intimidated");
                return Social(s, person, "intimidation", "nerve", Feeling.Fear, 4, "violence", dice, rng);
            case "bribe":
                if (player.Money < 100)
                {
                    return new("You don't have the cash.");
                }
                s.Put(player with { Money = player.Money - 100 });
                s.Put(s.Person(person.Id) with { Money = person.Money + 100 });
                Emotions.Push(s, person.Id, playerId, Feeling.Joy, 2);
                Emotions.Push(s, person.Id, playerId, Feeling.Trust, 1);
                Entropy.Record(s, "greed", 0.5f, "bribed");
                return new($"{name} pockets it smoothly.");
            case "attack":
                Entropy.Record(s, "violence", 1.5f, "attacked in conversation");
                return new($"You go for {name}.", Close: true, Hostile: true);
            default:
                return new("", Close: true);
        }
    }

    /// <summary>A contest of a social skill against their stat. Success pushes the wanted feeling; failure annoys them.</summary>
    static Reply Social(Store s, Person person, string skill, string resist, Feeling feeling, float strength, string sink, Dice dice, Rng rng)
    {
        var playerId = s.Game.PlayerId;
        var player = s.Person(playerId);
        var mine = player.Sheet.Value(Book.Current, skill, Emotions.Attitude(s, person.Id, playerId) * 2);
        var margin = Rolls.Contest(mine, person.Sheet.Value(Book.Current, resist), dice);
        Entropy.Record(s, sink, 1, skill);
        Interest.Touch(s, person.Id);
        if (margin > 0)
        {
            Emotions.Push(s, person.Id, playerId, feeling, strength + margin * 0.3f);
            var line = feeling == Feeling.Fear ? Book.Current.Text.Expand("#threatened#", rng) : Book.Current.Text.Expand("#thanks#", rng);
            var done = Quests.Talked(s, person.Id, convinced: true);
            return new($"✓ \"{line}\"{string.Concat(done.Select(q => $" (Quest complete: {q.Title})"))}");
        }
        Emotions.Push(s, person.Id, playerId, feeling == Feeling.Fear ? Feeling.Anger : Feeling.Disgust, 1.5f);
        Emotions.Spread(s, person.Id, playerId, Feeling.Disgust, 1.5f, null);
        return new($"✗ \"{Book.Current.Text.Expand("#insulted#", rng)}\"");
    }

    static string Article(string noun) => ("aeiou".Contains(noun.FirstOrDefault()) ? "an " : "a ") + noun;
}
