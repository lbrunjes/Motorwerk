namespace Inheritance;

/// <summary>Corporations, gangs, police and fixers. Each gets a leader (a stub person until met) and a sector.</summary>
public static class FactionGen
{
    public static Faction Create(Store s, Rng rng, string type, string role, string? name = null, string? sector = null)
    {
        var seed = rng.Next() | ((ulong)rng.Next() << 32);
        var r = new Rng(seed);
        name ??= type switch
        {
            "corp" => Names.Corp(r),
            "gang" => Names.Gang(r),
            "police" => "Civic Security",
            _ => Book.Current.Text.Expand("#handle#'s Network", r),
        };
        var thing = s.NewThing("faction", name, seed, detail: 1);
        var faction = s.Add(new Faction
        {
            Id = thing.Id,
            Type = type,
            Role = role,
            Sector = sector ?? (type == "corp" ? Book.Current.Text.Expand("#sector#", r) : "street"),
            Wealth = type == "corp" ? r.Range(6, 10) : r.Range(1, 4),
        });
        var leader = PersonGen.Stub(s, r.Fork("leader"), type == "corp" ? "executive" : type == "gang" ? "ganger" : "fixer", faction.Id);
        s.Add(new Membership
        {
            PersonId = leader.Id,
            FactionId = faction.Id,
            Rank = "leader",
        });
        return s.Put(faction with { LeaderId = leader.Id });
    }

    public static Faction? ByRole(Store s, string role) => s.Db.Factions.OrderBy(f => f.Id).FirstOrDefault(f => f.Role == role);

    /// <summary>The street gang that runs the district's back alleys.</summary>
    public static Faction? Gang(Store s) => s.Db.Factions.OrderBy(f => f.Id).FirstOrDefault(f => f.Type == "gang");
}
