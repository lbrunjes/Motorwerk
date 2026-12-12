namespace Inheritance;

/// <summary>A beat the director wants the scene to act on (spawn a squad at a door, auto-pause...).</summary>
public sealed record Beat(string Kind, string Message, IReadOnlyList<int> Spawned);

/// <summary>
/// The game director. On arrival in a place and every so many game minutes it looks at the tension, the
/// entropy sinks, the attacker's heat and what the player has shown interest in, then picks a beat:
/// a threat (a kill squad finds them), an ally (someone who likes them helps), a lead (backstory pointing at the
/// attacker), a promotion (someone the player keeps visiting becomes important) or a quiet moment.
/// It also runs the revenge plot: it chooses the vector the player's choices lean towards and offers each stage.
/// Beat *timing* uses real dice (so play doesn't feel clockwork); beat *content* is seeded.
/// </summary>
public static class Director
{
    public static List<Beat> Tick(Store s, Dice dice, bool arrival, Tuning tuning)
    {
        var beats = new List<Beat>();
        var state = s.Director;
        var game = s.Game;
        if (game.Phase != "playing")
        {
            return beats;
        }
        var since = game.Clock - state.LastBeat;
        if (since < (arrival ? tuning.BeatMinutes / 3 : tuning.BeatMinutes))
        {
            return beats;
        }
        var sinks = Entropy.Values(s);
        var rng = new Rng(Entropy.SeedFor(s, "beat", state.Beats));
        // tension (raised by each kill squad) fades over six game hours, and holds back the next squad meanwhile
        var tension = (float)Math.Max(0, state.Tension - since / 360.0);

        if (Advance(s, state, sinks, rng.Fork("revenge"), tuning) is { } plot)
        {
            beats.Add(plot);
        }

        var heat = s.Db.Factions.Where(f => f.Id == game.AttackerCorpId).Select(f => f.Heat).FirstOrDefault();
        var player = s.Person(game.PlayerId);
        var weights = new List<(string, double)>
        {
            ("threat", (0.25 + heat * 0.15 + sinks["exposure"] * 0.05 + sinks["violence"] * 0.03 + player.Sheet.Trait("enemy")) * (1.2 - tension)),
            ("ally", 0.4 + sinks["charm"] * 0.15 + sinks["loyalty"] * 0.2 + sinks["mercy"] * 0.2),
            ("lead", 0.5 + sinks["tech"] * 0.1 + sinks["stealth"] * 0.15 + player.Sheet.Trait("contacts") * 0.5),
            ("promote", 0.4),
            ("quiet", 0.8 + tension * 2),
        };
        var kind = Pick(weights, dice);
        var beat = kind switch
        {
            "threat" when s.Place(game.PlaceId).Template is not ("shop" or "clinic") => Threat(s, rng.Fork("threat"), heat),
            "ally" => Ally(s, rng.Fork("ally")),
            "lead" => Lead(s, rng.Fork("lead")),
            "promote" => Promote(s),
            _ => null,
        };
        if (beat is not null)
        {
            beats.Add(beat);
        }
        if (kind == "threat" && beat is not null)
        {
            tension = Math.Min(1, tension + 0.6f);
        }
        // the attacker slowly notices a player who makes noise, and every blow struck against it, whatever the
        // route; each level of heat takes more noise than the last
        var struck = s.Db.Quests.Count(q => q.Vector != "" && q.State == "done");
        if (sinks["exposure"] + sinks["violence"] + struck * tuning.StageNoise > (heat + 1) * (heat + 2) * 4)
        {
            var corp = s.Faction(game.AttackerCorpId);
            s.Put(corp with { Heat = corp.Heat + 1 });
            beats.Add(new("heat", $"{s.NameOf(corp.Id)} raises the bounty on your head.", []));
        }
        // re-read: the beats above may have changed the director's state (the revenge vector)
        s.Put(s.Director with
        {
            LastBeat = game.Clock,
            Beats = state.Beats + 1,
            LastKind = kind,
            Tension = tension,
        });
        return beats;
    }

    static string Pick(List<(string Kind, double Weight)> weights, Dice dice)
    {
        var total = weights.Sum(w => Math.Max(0, w.Weight));
        var roll = dice.Unit() * total;
        foreach (var (kind, weight) in weights)
        {
            roll -= Math.Max(0, weight);
            if (roll < 0)
            {
                return kind;
            }
        }
        return "quiet";
    }

    /// <summary>The revenge plot: offer the first stage once the player has found their feet, then each next stage.</summary>
    static Beat? Advance(Store s, DirectorState state, Dictionary<string, float> sinks, Rng rng, Tuning tuning)
    {
        var revenge = s.Db.Quests.Where(q => q.Vector != "").ToList();
        if (revenge.Any(q => q.State is "offered" or "active"))
        {
            return null;
        }
        var vector = state.Vector == "" ? Revenge.Lean(sinks) : state.Vector;
        var stage = revenge.Where(q => q.Vector == vector && q.State == "done").Select(q => q.Stage).DefaultIfEmpty(0).Max() + 1;
        if (stage > Revenge.Stages)
        {
            return null;
        }
        var giver = Giver(s);
        var quest = Revenge.Stage(s, vector, stage, giver, rng);
        // the target turns up only once the city has grown by a few places: more for each stage
        s.Put(quest with
        {
            State = "active",
            After = s.Db.Places.Count + tuning.LeadPlaces * stage,
        });
        s.Put(s.Director with { Vector = vector });
        var from = giver is { } g ? s.NameOf(g) : "An unknown caller";
        return new("plot", $"[COMM] {from}: \"{quest.Description}\"  — New lead: {quest.Title}", []);
    }

    /// <summary>Who brings the next revenge lead: someone who trusts the player, else the fixer.</summary>
    static int? Giver(Store s)
    {
        var player = s.Game.PlayerId;
        var candidates = s.Db.People.Where(p => p.Alive && p.Role != "player" && p.Role != "drone" && p.PlaceId != null)
            .Select(p => p.Id).ToList();
        var best = candidates.Select(id => (id, a: Emotions.Attitude(s, id, player))).Where(x => x.a >= 3).OrderByDescending(x => x.a).FirstOrDefault();
        if (best.id != 0)
        {
            return best.id;
        }
        return s.Db.People.Where(p => p.Occupation == "fixer" && p.Alive && p.PlaceId != null).Select(p => (int?)p.Id).FirstOrDefault();
    }

    /// <summary>A kill squad from the attacker arrives through one of the place's doors.</summary>
    static Beat Threat(Store s, Rng rng, int heat)
    {
        var game = s.Game;
        var place = s.Place(game.PlaceId);
        var exits = s.Db.Exits.Where(e => e.FromId == place.Id).ToList();
        var count = Math.Min(4, 2 + heat / 3);
        var spawned = new List<int>();
        for (var i = 0; i < count; i++)
        {
            var at = exits.Count > 0 ? LocationGen.Arrival(place, rng.Pick(exits).X, rng.Pick(exits).Y) : (place.Width / 2, place.Height / 2);
            var free = LocationGen.FreeTiles(s, place);
            if (free.Count > 0 && !LocationGen.Walkable(LocationGen.Tile(place, at.Item1, at.Item2)))
            {
                at = rng.Pick(free);
            }
            var p = PersonGen.Create(s, rng.Fork("squad", i), "enforcer", "squad", place.Id, at.Item1 + 0.5f, at.Item2 + 0.5f, game.AttackerCorpId,
                tier: heat >= 3 ? 2 : 1, stance: "hostile");
            spawned.Add(p.Id);
        }
        return new("threat", $"Boots on the stairs. A {s.NameOf(game.AttackerCorpId)} kill squad has found you.", spawned);
    }

    static Beat? Ally(Store s, Rng rng)
    {
        var player = s.Game.PlayerId;
        var friend = s.Db.People.Where(p => p.Alive && p.Role != "player" && p.Role != "drone" && p.PlaceId != null).Select(p => p.Id).ToList()
            .Select(id => (id, a: Emotions.Attitude(s, id, player))).Where(x => x.a >= 2).OrderByDescending(x => x.a).FirstOrDefault();
        if (friend.id == 0)
        {
            return null;
        }
        var gift = rng.Pick(["stim", "patch", "credstick", "medkit"]);
        ItemGen.Give(s, player, gift, rng.Next());
        Emotions.Push(s, player, friend.id, Feeling.Trust, 1);
        return new("ally", $"[COMM] {s.NameOf(friend.id)}: \"Thought you could use this.\" A courier drone drops off {Book.Current.Items[gift].Name.ToLowerInvariant()}.", []);
    }

    /// <summary>A piece of backstory pointing at the attacker.</summary>
    static Beat Lead(Store s, Rng rng)
    {
        var corp = s.Faction(s.Game.AttackerCorpId);
        var subject = rng.Chance(0.5) && corp.LeaderId is { } leader ? leader : corp.Id;
        s.Put(s.Thing(subject) with { Importance = s.Thing(subject).Importance + 1 });
        var facts = LoreGen.Reveal(s, subject, rng);
        return new("lead", facts.Count > 0 ? $"You hear something: {facts[0].Text}" : $"Whispers about {s.NameOf(subject)} follow you.", []);
    }

    /// <summary>Whoever the player keeps coming back to becomes more important to the story.</summary>
    static Beat? Promote(Store s)
    {
        var top = s.Db.Things.Where(t => t.Kind == "person" && t.Interest >= 3 && t.Importance < 3).OrderByDescending(t => t.Interest).FirstOrDefault();
        if (top is null)
        {
            return null;
        }
        s.Put(top with { Importance = top.Importance + 1 });
        if (top.Detail < 3)
        {
            PersonGen.Deepen(s, top.Id);
        }
        return new("promote", $"You find yourself thinking about {top.Name}.", []);
    }

    /// <summary>Something for "heard anything?": sometimes a real lead about the attacker, else street gossip.</summary>
    public static string Rumour(Store s, Rng rng)
    {
        var corp = s.Faction(s.Game.AttackerCorpId);
        if (rng.Chance(0.35))
        {
            var facts = LoreGen.Reveal(s, corp.Id, rng);
            if (facts.Count > 0)
            {
                return facts[0].Text;
            }
        }
        var gang = FactionGen.Gang(s);
        var place = s.Db.Things.Where(t => t.Kind == "place" && t.Known).OrderBy(t => t.Id).Select(t => t.Name).ToList();
        var vars = new Dictionary<string, string>
        {
            ["corp"] = s.NameOf(corp.Id),
            ["gang"] = gang is null ? "the crews" : s.NameOf(gang.Id),
            ["place"] = place.Count > 0 ? rng.Pick(place) : "the market",
        };
        return Book.Current.Text.Expand("#rumour#", rng, vars);
    }

    /// <summary>The game is won when the last stage of any revenge vector is done.</summary>
    public static string? Victory(Store s)
    {
        var final = s.Db.Quests.FirstOrDefault(q => q.Vector != "" && q.Stage == Revenge.Stages && q.State == "done");
        return final is null ? null : Revenge.Ending(final.Vector, s.NameOf(s.Game.AttackerCorpId));
    }
}
