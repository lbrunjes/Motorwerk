namespace Inheritance;

/// <summary>
/// One line of a cutscene: when it appears (seconds), who says it, and the words. The speaker "" is narration,
/// "card" is a title card in the middle of the screen, "news" is a news feed; anything else is a character.
/// </summary>
public readonly record struct CutLine(float At, string Speaker, string Text);

/// <summary>A cutscene's script: which one it is (the scene draws by this), how long it runs, its lines, where it goes after.</summary>
public sealed record CutScript(string Id, float Length, List<CutLine> Lines, string Next);

/// <summary>
/// The game's cutscene scripts, written from the save: the heir's name, the two corporations, the family drones
/// that came through the crash, the plot's witness. The intro plays after character creation; an ending plays
/// when the heir wins (one per revenge route) or dies.
/// </summary>
public static class Cutscenes
{
    public static CutScript For(Store s) => s.Game.Phase switch
    {
        "won" => Ending(s, s.Db.Quests.FirstOrDefault(q => q.Vector != "" && q.Stage == Revenge.Stages && q.State == "done")?.Vector ?? "blood"),
        "dead" => Death(s),
        _ => Intro(s),
    };

    /// <summary>Names the scripts need, read once.</summary>
    sealed record Cast(string Hero, string First, string Family, string Parent, string Attacker, string Drone, string Second, bool DroneAlive)
    {
        /// <summary>How people actually say a corporation's name: "Aurum", not "Aurum Holdings".</summary>
        public string ParentShort => Parent.Split(' ')[0];
        public string AttackerShort => Attacker.Split(' ')[0];

        public static Cast Of(Store s)
        {
            var hero = s.NameOf(s.Game.PlayerId);
            var parts = hero.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var drones = s.Db.People.Where(p => p.Role == "drone").OrderBy(p => p.Id).ToList();
            return new(hero, parts.FirstOrDefault() ?? hero, parts.Length > 1 ? parts[^1] : hero, s.NameOf(s.Game.ParentCorpId), s.NameOf(s.Game.AttackerCorpId),
                drones.Count > 0 ? s.NameOf(drones[0].Id) : "Valet", drones.Count > 1 ? s.NameOf(drones[1].Id) : "Bulldog", drones.Any(d => d.Alive));
        }
    }

    /// <summary>The night it all burned: the ride home, the blackout, the gunships, the tower, the fall.</summary>
    static CutScript Intro(Store s)
    {
        var c = Cast.Of(s);
        return new("intro", 38f,
        [
            new(0.6f, "card", "THE NINTH WARD  ·  02:04"),
            new(3.2f, c.Drone, $"Eleven minutes to {c.ParentShort} Tower, {c.First}. The family is waiting up for you."),
            new(7.2f, c.Second, "Tower's lit like a birthday cake. Every floor. Somebody's celebrating."),
            new(10.6f, "", "02:07. Every light in the Ninth Ward goes out at once."),
            new(13.2f, c.Drone, "Signal's gone on every band. That isn't weather."),
            new(15.6f, c.Second, "Contacts. Three gunships. No transponders, no markings."),
            new(18f, c.Drone, $"Markings or not, only {c.AttackerShort} flies those."),
            new(21.4f, c.First, "Mom? Dad? Pick up. Pick up. Pick up—"),
            new(24f, c.Second, "Lock tone! They've painted us!"),
            new(25.4f, c.Drone, $"Brace, {c.First}!"),
            new(29.6f, "", "Everything you were born to inherit burned that night."),
            new(32.4f, "", "You didn't."),
            new(34.4f, "card", "INHERITANCE"),
        ], "explore");
    }

    static CutScript Ending(Store s, string vector)
    {
        var c = Cast.Of(s);
        var corp = c.Attacker.ToUpperInvariant();
        var closing = Revenge.Ending(vector, c.Attacker);
        var witness = s.Db.Quests.Where(q => q.Vector == vector && q.Stage == 1).Select(q => q.TargetId).FirstOrDefault();
        var voice = c.DroneAlive ? c.Drone : "Mother";
        List<CutLine> lines = vector switch
        {
            "blood" =>
            [
                new(0.6f, "card", $"{corp} TOWER  ·  05:52"),
                new(2.4f, "news", $"The chairman of {c.Attacker} was found dead in the executive suite. Security reports no forced entry."),
                new(6.8f, "news", "Staff have been sent home. All of them. Nobody is saying who they're afraid of."),
                new(10.6f, voice, c.DroneAlive ? $"It's done, {c.First}. They know the name {c.Family} now." : $"It's done, kid. They know the name {c.Family} now."),
                new(14.2f, "", closing),
            ],
            "ruin" =>
            [
                new(0.6f, "card", $"{corp} TOWER  ·  09:30  ·  MARKET OPEN"),
                new(2.4f, "news", $"Trading in {c.Attacker} is halted after a ninety-eight percent fall in four minutes."),
                new(6.8f, "news", "Payroll is frozen. The board isn't answering calls. The lights are going out floor by floor."),
                new(10.6f, "Mother", $"Twenty years I moved {c.ParentShort}'s money in the dark. Never saw money move like that."),
                new(14.2f, "", closing),
            ],
            _ =>
            [
                new(0.6f, "card", "06:00  ·  EVERY FEED IN THE CITY"),
                new(2.4f, "news", $"The footage you're about to see was recorded the night {c.ParentShort} Tower fell."),
                new(6.8f, "news", $"{c.Attacker} has declined to comment. Its board resigned an hour ago."),
                new(10.6f, witness is { } w ? s.NameOf(w) : "The witness", "I saw it. I was too scared to say so. Now everybody's seen it."),
                new(14.2f, "", closing),
            ],
        };
        lines.Add(new(19.4f, "card", "INHERITANCE CLAIMED"));
        return new("ending:" + vector, 23f, lines, "end");
    }

    /// <summary>The heir dies: rain, the street, and the line ending.</summary>
    static CutScript Death(Store s)
    {
        var c = Cast.Of(s);
        var player = s.Person(s.Game.PlayerId);
        var place = player.PlaceId is { } at ? s.NameOf(at).ToUpperInvariant() : "THE STREET";
        return new("death", 17f,
        [
            new(0.6f, "card", $"{place}  ·  {ExploreScene.ClockText(s.Game.Clock).ToUpperInvariant()}"),
            new(2.4f, "", $"The rain doesn't stop for {c.Hero}."),
            new(5.8f, c.DroneAlive ? c.Drone : "Mother", c.DroneAlive ? $"{c.First}? {c.First}, get up. Please get up." : $"Pick up, kid. Pick up."),
            new(9.4f, "", $"{c.Attacker} never even learns the name of the heir who came for them."),
            new(13.4f, "card", "THE LINE ENDS"),
        ], "end");
    }
}
