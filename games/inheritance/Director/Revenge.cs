namespace Inheritance;

/// <summary>
/// The ways to get revenge on the corporation that destroyed the player's family. Each vector is three stages;
/// the director offers the next stage once the last is done, and the vector it offers first follows the sinks
/// (violent players get "blood", technical or greedy ones "ruin", talkers and the merciful "exposure").
/// </summary>
public static class Revenge
{
    public static readonly string[] Vectors = ["blood", "ruin", "exposure"];

    public static string Title(string vector) => vector switch
    {
        "blood" => "Blood for Blood",
        "ruin" => "Bankrupt Them",
        _ => "Burn It All Down (Publicly)",
    };

    /// <summary>Which vector the player's choices lean towards.</summary>
    public static string Lean(IReadOnlyDictionary<string, float> sinks)
    {
        var blood = sinks["violence"] * 1.0f + sinks["loyalty"] * 0.3f;
        var ruin = sinks["tech"] + sinks["greed"] + sinks["stealth"] * 0.5f;
        var exposure = sinks["charm"] + sinks["mercy"] + sinks["exposure"];
        return blood >= ruin && blood >= exposure ? "blood" : ruin >= exposure ? "ruin" : "exposure";
    }

    public const int Stages = 3;

    /// <summary>Creates the quest for a stage of a vector. The giver is whoever the director chose.</summary>
    public static Quest Stage(Store s, string vector, int stage, int? giverId, Rng rng)
    {
        var corp = s.NameOf(s.Game.AttackerCorpId);
        return (vector, stage) switch
        {
            ("blood", 1) => QuestGen.Kill(s, rng, giverId, "enforcer", "hideout", "The Butcher of the Ninth Ward",
                $"{{target}} led the ground team the night your family died. They hide out somewhere below the streets.", 1500, vector, stage, tier: 2),
            ("blood", 2) => QuestGen.Fetch(s, rng, giverId, "keycard", "plaza", "Keys to the Tower",
                $"A {corp} security chief carries an executive keycard. Take it, by any means.", 1000, vector, stage),
            ("blood", 3) => QuestGen.Kill(s, rng, giverId, "executive", "corp_floor", "The Chairman",
                $"{{target}} signed the order. They are on the top floor of the {corp} tower.", 0, vector, stage, tier: 3),

            ("ruin", 1) => QuestGen.Fetch(s, rng, giverId, "shard", "alley", "Courier's Shard",
                $"A {corp} courier cuts through the back alleys with their offshore ledgers. Get the shard.", 1200, vector, stage),
            ("ruin", 2) => QuestGen.Hack(s, rng, giverId, "corp_lobby", "Inside the Firewall",
                $"Jack the secure terminal in the {corp} lobby and plant a worm in their treasury.", 1500, vector, stage),
            ("ruin", 3) => QuestGen.Hack(s, rng, giverId, "corp_floor", "Pull the Plug",
                $"Trigger the worm from the executive floor. Watch {corp}'s stock price go to zero.", 0, vector, stage),

            ("exposure", 1) => QuestGen.Talk(s, rng, giverId, "A Witness",
                $"Someone saw what {corp} did and is too scared to say it. Find them, convince them.", 600, vector, stage, pending: "apartment"),
            ("exposure", 2) => QuestGen.Fetch(s, rng, giverId, "shard", "roof", "The Footage",
                $"The witness hid drone footage of the attack in a dead drop on the rooftops.", 1000, vector, stage),
            _ => GoPublic(s, vector, stage),
        };
    }

    /// <summary>
    /// Exposure's last stage: take stage 2's footage to a journalist the witness trusts. They wait out in a plaza,
    /// and the attacker's hunters are waiting there too.
    /// </summary>
    static Quest GoPublic(Store s, string vector, int stage)
    {
        var footage = s.Db.Quests.Where(q => q.Vector == vector && q.Stage == 2).Select(q => q.TargetId).FirstOrDefault();
        var witness = s.Db.Quests.Where(q => q.Vector == vector && q.Stage == 1).Select(q => q.TargetId).FirstOrDefault();
        var journalist = PersonGen.Stub(s, new Rng(Seed.Of(vector, stage, "journalist")), "journalist");
        s.Put(s.Thing(journalist.Id) with
        {
            Known = true,
            Importance = 3,
        });
        var thing = s.NewThing("quest", "Go Public", Seed.Of(vector, stage), detail: 1, known: true);
        var quest = s.Add(new Quest
        {
            Id = thing.Id,
            Template = "deliver",
            Goal = "deliver",
            GiverId = journalist.Id,
            TargetId = footage,
            Pending = "plaza",
            Title = "Go Public",
            Description = $"{s.NameOf(witness)} knows a journalist, {s.NameOf(journalist.Id)}, who will put the footage on every screen in the city. "
                + "They will meet you in a public plaza.",
            Vector = vector,
            Stage = stage,
            State = "active",
        });
        QuestGen.EnsureRoute(s, "plaza");
        return quest;
    }

    public static string Ending(string vector, string corp) => vector switch
    {
        "blood" => $"The chairman of {corp} is dead. The tower stands, but everyone in it now knows your name, and they are afraid.",
        "ruin" => $"{corp}'s accounts empty overnight. By morning the company that destroyed your family is a line in a bankruptcy court.",
        _ => $"The footage runs on every screen in the city. {corp}'s board resigns in disgrace, and the investigations begin.",
    };
}
