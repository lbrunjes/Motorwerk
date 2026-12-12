namespace Inheritance;

public sealed record ExitOption(string Kind, string Template, double Chance);

public sealed record Spawn(string Occupation, string Role, double Chance, int Count = 1, string Faction = "", string Stance = "calm");

public sealed record PlaceTemplate(string Id, string Biome, (int Min, int Max) W, (int Min, int Max) H, ExitOption[] Exits,
    (string Kind, int Count)[] Props, Spawn[] People, float Wear);

/// <summary>
/// Places are generated lazily. An exit starts with no destination (ToId null) and only a template and a label;
/// the first time anyone goes through, the place behind it is built: its tile layout, its own unexplored exits,
/// props, people and anything a quest is waiting to put there. Containers are filled only when searched.
/// Everything is seeded from the world seed, the exit and the player's entropy digest.
/// </summary>
public static class LocationGen
{
    public static readonly IReadOnlyDictionary<string, PlaceTemplate> Templates = new[]
    {
        new PlaceTemplate("shop", "shop", (11, 14), (8, 10),
            [new("backdoor", "alley", 0.6), new("backdoor", "backyard", 0.4), new("stairs", "apartment", 0.35)],
            [("shelf", 3), ("crate", 1), ("plant", 1), ("sign", 1)],
            [new("shopkeeper", "shopkeeper", 1), new("courier", "npc", 0.3)], 0.25f),
        new PlaceTemplate("bar", "bar", (16, 18), (10, 12),
            [new("backdoor", "alley", 0.8), new("stairs", "apartment", 0.5)],
            [("table", 3), ("chair", 4), ("sign", 2), ("plant", 1)],
            [new("bartender", "shopkeeper", 1), new("courier", "npc", 0.6, 2), new("fixer", "npc", 0.5), new("ganger", "npc", 0.4, 1, "gang")], 0.35f),
        new PlaceTemplate("clinic", "clinic", (10, 12), (8, 9),
            [new("backdoor", "alley", 0.7)],
            [("bed", 2), ("terminal", 1), ("shelf", 2)],
            [new("street doc", "shopkeeper", 1)], 0.2f),
        new PlaceTemplate("alley", "alley", (24, 30), (8, 10),
            [new("grate", "sewer", 0.6), new("ladder", "roof", 0.6), new("backdoor", "shop", 0.35), new("door", "apartment", 0.3), new("gate", "street", 0.35)],
            [("dumpster", 2), ("crate", 1), ("barrel", 2), ("pipe", 1), ("debris", 2), ("sign", 1)],
            [new("ganger", "npc", 0.4, 2, "gang"), new("dealer", "npc", 0.3), new("courier", "npc", 0.2)], 0.8f),
        new PlaceTemplate("backyard", "alley", (12, 14), (10, 12),
            [new("gate", "alley", 0.7), new("ladder", "roof", 0.5)],
            [("crate", 2), ("barrel", 1), ("plant", 2), ("debris", 2)],
            [new("cook", "npc", 0.3)], 0.6f),
        new PlaceTemplate("sewer", "sewer", (34, 40), (20, 24),
            [new("ladder", "alley", 0.5), new("stairs", "sewer", 0.5), new("door", "hideout", 0.3)],
            [("pipe", 4), ("debris", 3), ("barrel", 2), ("crate", 1)],
            [new("ganger", "npc", 0.3, 2, "gang"), new("preacher", "npc", 0.3)], 0.9f),
        new PlaceTemplate("roof", "roof", (20, 26), (14, 18),
            [new("gate", "roof", 0.6), new("stairs", "apartment", 0.4)],
            [("pipe", 3), ("sign", 1), ("crate", 1), ("plant", 1)],
            [new("netrunner", "npc", 0.25)], 0.5f),
        new PlaceTemplate("apartment", "apartment", (10, 12), (8, 10),
            [],
            [("bed", 1), ("couch", 1), ("terminal", 1), ("table", 1), ("plant", 1), ("shelf", 1)],
            [new("resident", "npc", 0.7)], 0.4f),
        new PlaceTemplate("hideout", "sewer", (16, 20), (12, 14),
            [],
            [("crate", 3), ("table", 1), ("safe", 1), ("barrel", 2), ("couch", 1)],
            [new("ganger", "squad", 1, 1, "gang", "hostile"), new("ganger", "squad", 0.4, 1, "gang", "hostile")], 0.85f),
        new PlaceTemplate("street", "street", (36, 44), (14, 14),
            [new("door", "shop", 1), new("door", "shop", 0.7), new("door", "bar", 0.5), new("door", "clinic", 0.3),
             new("gate", "alley", 1), new("street", "street", 0.5), new("street", "plaza", 0.2)],
            [("vending", 2), ("sign", 3), ("plant", 2), ("barrel", 1)],
            [new("courier", "npc", 0.8, 2), new("cook", "npc", 0.4), new("cop", "npc", 0.3, 1, "police")], 0.6f),
        new PlaceTemplate("plaza", "corp", (30, 32), (18, 18),
            [new("door", "corp_lobby", 1)],
            [("plant", 4), ("sign", 2), ("vending", 1)],
            [new("security guard", "guard", 1, 2, "attacker"), new("executive", "npc", 0.5), new("courier", "npc", 0.6, 2)], 0.1f),
        new PlaceTemplate("corp_lobby", "corp", (22, 24), (14, 14),
            [new("stairs", "corp_floor", 1)],
            [("counter", 1), ("plant", 3), ("couch", 2), ("terminal", 1)],
            [new("security guard", "guard", 1, 3, "attacker")], 0.05f),
        new PlaceTemplate("corp_floor", "corp", (24, 26), (16, 16),
            [],
            [("terminal", 2), ("table", 1), ("couch", 1), ("plant", 2), ("safe", 1)],
            [new("security guard", "guard", 1, 1, "attacker", "hostile"), new("security guard", "guard", 0.5, 1, "attacker", "hostile")], 0.05f),
    }.ToDictionary(t => t.Id);

    public static readonly string[] SolidProps = ["crate", "terminal", "counter", "bed", "wreck", "vending", "table", "barrel", "dumpster", "shelf", "couch", "pipe", "safe"];
    public static readonly string[] ContainerProps = ["crate", "dumpster", "shelf", "safe", "barrel"];

    static readonly Dictionary<string, string[]> ShopStock = new()
    {
        ["noodle bar"] = ["food"],
        ["pawn shop"] = ["street", "tech"],
        ["chop clinic"] = ["medical"],
        ["gun store"] = ["weapon"],
        ["electronics stall"] = ["tech"],
        ["bodega"] = ["food", "street"],
        ["pharmacy"] = ["medical"],
        ["tattoo parlour"] = ["street"],
    };

    public static bool Walkable(char tile) => tile is '.' or ',' or 'D';

    public static char Tile(Place p, int x, int y) => x < 0 || y < 0 || x >= p.Width || y >= p.Height ? '#' : p.Tiles[y * p.Width + x];

    /// <summary>The label an exit shows before anyone has been through it (and the name of shops behind doors).</summary>
    public static string LabelFor(Store s, string template, string kind, Rng rng) => template switch
    {
        "shop" => Names.Shop(rng),
        "bar" => Book.Current.Text.Expand("The #gang_adj# #shop_word#", rng),
        "clinic" => Book.Current.Text.Expand("#first#'s Clinic", rng),
        "street" => Book.Current.Text.Expand("#district#", rng),
        "plaza" => "Uptown Transit",
        "corp_lobby" => $"{s.NameOf(s.Game.AttackerCorpId)} Tower",
        "corp_floor" => "Executive Elevator",
        "hideout" => "Rusted Bulkhead",
        "sewer" => kind == "stairs" ? "Deeper Tunnels" : "Sewer Grate",
        "roof" => kind == "gate" ? "Plank to the Next Roof" : "Fire Escape",
        "apartment" => "Stairs Up",
        "backyard" => "Back Door",
        "alley" => kind == "backdoor" ? "Back Door" : "Alley",
        _ => template,
    };

    public static string KindFor(string template) => template switch
    {
        "sewer" => "grate",
        "roof" => "ladder",
        "alley" => "gate",
        "apartment" or "corp_floor" => "stairs",
        "street" or "plaza" => "street",
        "backyard" => "backdoor",
        _ => "door",
    };

    /// <summary>The kind of exit that leads back: a sewer's way up is a ladder, a fire escape's way down a ladder too.</summary>
    static string ReturnKind(string kind, string toTemplate) => (kind, toTemplate) switch
    {
        ("grate", _) => "ladder",
        ("ladder", "roof") => "ladder",
        ("ladder", _) => "grate",
        _ => kind,
    };

    static bool IsWallExit(string kind) => kind is "door" or "backdoor" or "stairs" or "gate" or "street";

    /// <summary>Builds the place behind an exit and links the two both ways. Returns the existing place if it was already built.</summary>
    public static Place Enter(Store s, Exit exit)
    {
        if (exit.ToId is { } existing)
        {
            return s.Place(existing);
        }
        var from = s.Place(exit.FromId);
        var rng = new Rng(Entropy.SeedFor(s, "place", exit.Id));
        var template = Templates.GetValueOrDefault(exit.Template) ?? Templates["alley"];
        var name = NameFor(s, template.Id, exit, from, rng.Fork("name"));
        var place = Build(s, template, name, rng, from.Id, from.District);

        // the way back, on the side of the new place, and where each side arrives
        var tiles = place.Tiles.ToCharArray();
        var kind = ReturnKind(exit.Kind, template.Id);
        var back = Spot(tiles, place.Width, place.Height, IsWallExit(kind), rng, [], preferBottom: true);
        tiles[back.Y * place.Width + back.X] = 'D';
        place = s.Put(place with { Tiles = new string(tiles) });
        var arriveHere = Arrival(place, back.X, back.Y);
        var arriveThere = Arrival(from, exit.X, exit.Y);
        s.Add(new Exit
        {
            FromId = place.Id,
            ToId = from.Id,
            X = back.X,
            Y = back.Y,
            Kind = kind,
            Label = s.NameOf(from.Id),
            Template = from.Template,
            ToX = arriveThere.X,
            ToY = arriveThere.Y,
        });
        s.Put(exit with
        {
            ToId = place.Id,
            ToX = arriveHere.X,
            ToY = arriveHere.Y,
        });

        Furnish(s, place, template, rng.Fork("props"));
        Populate(s, place, template, rng.Fork("people"));
        PlacePending(s, place, rng.Fork("pending"));
        // a target still waiting (too early to appear here) keeps a way to a place where it can
        foreach (var pending in s.Db.Quests.Where(q => q.Pending != "" && q.State is "offered" or "active").Select(q => q.Pending).Distinct().ToList())
        {
            QuestGen.EnsureRoute(s, pending);
        }
        return s.Place(place.Id);
    }

    static string NameFor(Store s, string template, Exit exit, Place from, Rng rng) => template switch
    {
        "shop" or "bar" or "clinic" or "street" or "plaza" or "corp_lobby" => exit.Label,
        "alley" => $"Alley behind {s.NameOf(from.Id)}",
        "backyard" => $"Yard behind {s.NameOf(from.Id)}",
        "sewer" => rng.Pick(["Storm Drains", "Old Mains", "Flood Tunnels", "Drowned Lines"]),
        "roof" => $"Rooftops above {s.NameOf(from.Id)}",
        "apartment" => Book.Current.Text.Expand("Flat #num#", rng, new Dictionary<string, string> { ["num"] = rng.Range(2, 40).ToString() }),
        "hideout" => $"{s.NameOf(FactionGen.Gang(s)?.Id)} Hideout",
        "corp_floor" => $"{s.NameOf(s.Game.AttackerCorpId)} Executive Floor",
        _ => template,
    };

    /// <summary>Creates the place row and its tiles and unexplored exits (no props or people yet).</summary>
    public static Place Build(Store s, PlaceTemplate t, string name, Rng rng, int? parentId, string district)
    {
        var w = rng.Range(t.W.Min, t.W.Max + 1);
        var h = rng.Range(t.H.Min, t.H.Max + 1);
        var tiles = Layout(t.Id, w, h, rng.Fork("layout"));
        var thing = s.NewThing("place", name, rng.Next(), detail: 1, known: true);
        var place = s.Add(new Place
        {
            Id = thing.Id,
            Template = t.Id,
            Biome = t.Biome,
            Width = w,
            Height = h,
            Tiles = new string(tiles),
            ParentId = parentId,
            District = district,
            Wear = Math.Clamp(t.Wear + rng.Range(-0.15f, 0.15f), 0, 1),
        });
        var pending = s.Db.Quests.Where(q => q.Pending != "" && (q.State == "offered" || q.State == "active")).Select(q => q.Pending).ToList();
        var chosen = new HashSet<string>();
        foreach (var option in t.Exits)
        {
            var forced = pending.Any(p => p == option.Template || QuestGen.ParentTemplate(p) == option.Template) && !chosen.Contains(option.Template);
            // a shop's back door goes to an alley or a backyard, never both
            if (option.Kind == "backdoor" && chosen.Any(c => c is "alley" or "backyard") && !forced)
            {
                continue;
            }
            if (forced || rng.Chance(option.Chance))
            {
                place = AddExit(s, place, option.Template, rng.Fork("exit", option.Template, chosen.Count), option.Kind);
                chosen.Add(option.Template);
            }
        }
        return place;
    }

    /// <summary>Adds an unexplored exit of a template to a place, cutting a door into a wall if needed.</summary>
    public static Place AddExit(Store s, Place place, string template, Rng rng, string? kind = null)
    {
        kind ??= KindFor(template);
        var tiles = place.Tiles.ToCharArray();
        var taken = s.Db.Exits.Where(e => e.FromId == place.Id).Select(e => new { e.X, e.Y }).AsEnumerable().Select(e => (e.X, e.Y)).ToList();
        var spot = Spot(tiles, place.Width, place.Height, IsWallExit(kind), rng, taken, preferBottom: false);
        tiles[spot.Y * place.Width + spot.X] = 'D';
        place = s.Put(place with { Tiles = new string(tiles) });
        s.Add(new Exit
        {
            FromId = place.Id,
            X = spot.X,
            Y = spot.Y,
            Kind = kind,
            Template = template,
            Label = LabelFor(s, template, kind, rng),
            Locked = template is "corp_floor" or "hideout" && rng.Chance(0.5),
        });
        return place;
    }

    static readonly (int X, int Y)[] Around = [(0, 1), (0, -1), (1, 0), (-1, 0), (1, 1), (-1, 1), (1, -1), (-1, -1)];

    /// <summary>The floor tile nearest an exit where someone coming through it stands: next to it if possible, never the exit or a wall.</summary>
    public static (int X, int Y) Arrival(Place p, int x, int y, IReadOnlySet<(int X, int Y)>? blocked = null)
    {
        bool Open((int X, int Y) t) => Tile(p, t.X, t.Y) is '.' or ',' && blocked?.Contains(t) != true;
        // how much floor a tile opens onto without stepping on an exit: a dead-end nook behind a ladder is a trap
        int Room((int X, int Y) from)
        {
            var room = new HashSet<(int, int)> { from };
            var flood = new Queue<(int X, int Y)>([from]);
            while (flood.Count > 0 && room.Count < 200)
            {
                var at = flood.Dequeue();
                foreach (var (dx, dy) in Around.Take(4))
                {
                    var next = (at.X + dx, at.Y + dy);
                    if (Open(next) && room.Add(next))
                    {
                        flood.Enqueue(next);
                    }
                }
            }
            return room.Count;
        }
        // walk out over walkable tiles, so the arrival is on the exit's side of any wall, and take the nearest ring of floor found
        var seen = new HashSet<(int, int)> { (x, y) };
        var ring = new List<(int X, int Y)> { (x, y) };
        while (ring.Count > 0)
        {
            var next = new List<(int X, int Y)>();
            foreach (var at in ring)
            {
                foreach (var (dx, dy) in Around)
                {
                    var t = (X: at.X + dx, Y: at.Y + dy);
                    if (seen.Add(t) && Walkable(Tile(p, t.X, t.Y)))
                    {
                        next.Add(t);
                    }
                }
            }
            var floors = next.Where(Open).ToList();
            if (floors.Count > 0)
            {
                return floors.MaxBy(Room);
            }
            ring = next;
        }
        // an exit sealed in by walls (an old save): the nearest floor anywhere
        var floor = Enumerable.Range(0, p.Width * p.Height)
            .Select(i => (X: i % p.Width, Y: i / p.Width))
            .Where(t => Tile(p, t.X, t.Y) is '.' or ',' && blocked?.Contains(t) != true)
            .OrderBy(t => Math.Abs(t.X - x) + Math.Abs(t.Y - y))
            .ToList();
        return floor.Count > 0 ? floor[0] : (x, y);
    }

    /// <summary>Fixes a place saved before exits were always reachable: moves sealed exits onto open ground and arrivals out of walls.</summary>
    public static Place Repair(Store s, Place place)
    {
        foreach (var exit in s.Db.Exits.Where(e => e.FromId == place.Id).ToList())
        {
            var open = Around.Take(4).Any(d => Tile(place, exit.X + d.X, exit.Y + d.Y) is '.' or ',');
            if (open)
            {
                continue;
            }
            var tiles = place.Tiles.ToCharArray();
            tiles[exit.Y * place.Width + exit.X] = '#';
            var taken = s.Db.Exits.Where(e => e.FromId == place.Id && e.Id != exit.Id).Select(e => (e.X, e.Y)).ToList();
            var spot = Spot(tiles, place.Width, place.Height, IsWallExit(exit.Kind), new Rng(Entropy.SeedFor(s, "repair", exit.Id)), taken, preferBottom: true);
            tiles[spot.Y * place.Width + spot.X] = 'D';
            place = s.Put(place with { Tiles = new string(tiles) });
            s.Put(exit with
            {
                X = spot.X,
                Y = spot.Y,
            });
            // whoever comes back through it arrives beside its new spot
            foreach (var into in s.Db.Exits.Where(e => e.ToId == place.Id && e.FromId == exit.ToId).ToList())
            {
                var arrive = Arrival(place, spot.X, spot.Y);
                s.Put(into with
                {
                    ToX = arrive.X,
                    ToY = arrive.Y,
                });
            }
        }
        foreach (var into in s.Db.Exits.Where(e => e.ToId == place.Id).ToList())
        {
            if (Tile(place, into.ToX, into.ToY) is not ('.' or ','))
            {
                var arrive = Arrival(place, into.ToX, into.ToY);
                s.Put(into with
                {
                    ToX = arrive.X,
                    ToY = arrive.Y,
                });
            }
        }
        return place;
    }

    /// <summary>A free exit spot: a wall tile with floor on its inner side, or an open floor tile, away from other exits.</summary>
    static (int X, int Y) Spot(char[] tiles, int w, int h, bool wall, Rng rng, List<(int X, int Y)> taken, bool preferBottom)
    {
        char At(int x, int y) => x < 0 || y < 0 || x >= w || y >= h ? '#' : tiles[y * w + x];
        bool Floor(int x, int y) => At(x, y) is '.' or ',';
        bool Clear(int x, int y) => taken.All(t => Math.Abs(t.X - x) + Math.Abs(t.Y - y) >= 4);
        var candidates = new List<(int X, int Y)>();
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                if (!Clear(x, y))
                {
                    continue;
                }
                if (wall && At(x, y) is '#' or 'W')
                {
                    var inward = (Floor(x, y + 1) && At(x, y - 1) is '#' or 'W') || (Floor(x, y - 1) && At(x, y + 1) is '#' or 'W')
                        || (Floor(x + 1, y) && At(x - 1, y) is '#' or 'W') || (Floor(x - 1, y) && At(x + 1, y) is '#' or 'W');
                    if (inward && x > 0 && x < w - 1)
                    {
                        candidates.Add((x, y));
                    }
                }
                else if (!wall && Floor(x, y) && Floor(x + 1, y) && Floor(x - 1, y) && Floor(x, y + 1) && Floor(x, y - 1))
                {
                    candidates.Add((x, y));
                }
            }
        }
        // nothing fits the strict rules (a sewer has no plus of floor near its edge): relax them rather than cut an exit into solid rock
        if (candidates.Count == 0)
        {
            for (var y = 1; y < h - 1; y++)
            {
                for (var x = 1; x < w - 1; x++)
                {
                    var floors = new[] { Floor(x + 1, y), Floor(x - 1, y), Floor(x, y + 1), Floor(x, y - 1) }.Count(f => f);
                    var fits = wall ? At(x, y) is '#' or 'W' && floors > 0 : Floor(x, y) && floors >= 3;
                    if (fits && !taken.Contains((x, y)))
                    {
                        candidates.Add((x, y));
                    }
                }
            }
        }
        if (candidates.Count == 0)
        {
            candidates = [.. Enumerable.Range(0, w * h).Select(i => (X: i % w, Y: i / w)).Where(t => Floor(t.X, t.Y) && !taken.Contains(t))];
        }
        if (candidates.Count == 0)
        {
            return (w / 2, h - 1);
        }
        if (preferBottom)
        {
            var bottom = candidates.Where(c => c.Y >= h - 2).ToList();
            if (bottom.Count > 0)
            {
                return bottom.OrderBy(c => Math.Abs(c.X - w / 2)).First();
            }
        }
        return rng.Pick(candidates);
    }

    // ---------------- layouts ----------------

    /// <summary>The tile layout for a template: '#' wall, 'W' window, '.' floor, ',' alternate floor, '~' water.</summary>
    public static char[] Layout(string template, int w, int h, Rng rng)
    {
        var t = new char[w * h];
        void Set(int x, int y, char c)
        {
            if (x >= 0 && y >= 0 && x < w && y < h)
            {
                t[y * w + x] = c;
            }
        }
        char Get(int x, int y) => x >= 0 && y >= 0 && x < w && y < h ? t[y * w + x] : '#';
        void Fill(int x0, int y0, int x1, int y1, char c)
        {
            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0; x <= x1; x++)
                {
                    Set(x, y, c);
                }
            }
        }

        switch (template)
        {
            case "street":
                Fill(0, 0, w - 1, h - 1, '.');
                Fill(0, 0, w - 1, 2, '#');
                Fill(0, h - 2, w - 1, h - 1, '#');
                Fill(0, 6, w - 1, h - 7, ',');
                for (var x = 2; x < w - 2; x += rng.Range(3, 6))
                {
                    Set(x, 2, 'W');
                    Set(x, h - 2, 'W');
                }
                Fill(0, 3, 0, h - 3, '#');
                Fill(w - 1, 3, w - 1, h - 3, '#');
                break;
            case "plaza":
                Fill(0, 0, w - 1, h - 1, '#');
                Fill(1, 4, w - 2, h - 2, '.');
                for (var y = 6; y < h - 2; y += 4)
                {
                    Fill(3, y, w - 4, y, ',');
                }
                for (var x = 2; x < w - 2; x += 2)
                {
                    Set(x, 3, 'W');
                }
                break;
            case "alley":
                Fill(0, 0, w - 1, h - 1, '#');
                Fill(1, 1, w - 2, h - 2, '.');
                for (var x = 2; x < w - 2; x++)
                {
                    if (rng.Chance(0.12))
                    {
                        Fill(x, 1, x + rng.Range(0, 2), rng.Range(1, 3), '#');
                    }
                    if (rng.Chance(0.12))
                    {
                        Fill(x, h - 1 - rng.Range(1, 3), x + rng.Range(0, 2), h - 2, '#');
                    }
                }
                Fill(1, h / 2 - 1, w - 2, h / 2, '.');
                break;
            case "sewer":
                Fill(0, 0, w - 1, h - 1, '#');
                var mid = h / 2;
                Fill(1, mid - 2, w - 2, mid + 2, '.');
                Fill(1, mid, w - 2, mid, '~');
                for (var x = 3; x < w - 4; x += rng.Range(6, 10))
                {
                    var up = rng.Chance(0.5);
                    var len = rng.Range(4, h / 2 - 1);
                    Fill(x, up ? mid - 2 - len : mid + 2, x + 2, up ? mid - 2 : mid + 2 + len, '.');
                    Set(x + 1, mid, ',');
                    Set(x, mid, ',');
                    Set(x + 2, mid, ',');
                    if (rng.Chance(0.5))
                    {
                        var ry = up ? Math.Max(1, mid - 2 - len) : Math.Min(h - 5, mid + len);
                        Fill(Math.Max(1, x - 2), ry, Math.Min(w - 2, x + 4), Math.Min(h - 2, ry + 3), '.');
                    }
                }
                Set(1, mid, ',');
                Set(w - 2, mid, ',');
                break;
            case "roof":
                Fill(0, 0, w - 1, h - 1, '#');
                Fill(1, 1, w - 2, h - 2, '.');
                for (var i = 0; i < 3; i++)
                {
                    var bx = rng.Range(3, w - 6);
                    var by = rng.Range(3, h - 5);
                    Fill(bx, by, bx + rng.Range(1, 3), by + rng.Range(1, 2), '#');
                }
                Fill(1, h / 2, w - 2, h / 2, ',');
                break;
            case "corp_lobby" or "corp_floor":
                Fill(0, 0, w - 1, h - 1, '#');
                Fill(1, 1, w - 2, h - 2, '.');
                Fill(w / 2 - 2, 1, w / 2 + 1, h - 2, ',');
                for (var x = 3; x < w - 3; x += 6)
                {
                    Set(x, 3, '#');
                    Set(x, h - 4, '#');
                }
                for (var x = 2; x < w - 2; x += 3)
                {
                    Set(x, 0, 'W');
                }
                break;
            default:
                // rooms: shops, bars, clinics, apartments, hideouts, backyards
                Fill(0, 0, w - 1, h - 1, '#');
                Fill(1, 1, w - 2, h - 2, '.');
                if (template is "bar" or "apartment" or "corp_floor")
                {
                    Fill(w / 2 - 2, h / 2 - 1, w / 2 + 2, h / 2 + 1, ',');
                }
                if (template is "shop" or "bar" or "clinic")
                {
                    for (var x = 2; x < w - 2; x += 3)
                    {
                        Set(x, h - 1, 'W');
                    }
                }
                if (template == "hideout")
                {
                    Fill(w / 2, 1, w / 2, h / 2 - 2, '#');
                }
                break;
        }
        // keep the outer ring solid so nobody walks off the map
        for (var x = 0; x < w; x++)
        {
            if (Get(x, 0) is '.' or ',')
            {
                Set(x, 0, '#');
            }
            if (Get(x, h - 1) is '.' or ',')
            {
                Set(x, h - 1, '#');
            }
        }
        for (var y = 0; y < h; y++)
        {
            if (Get(0, y) is '.' or ',')
            {
                Set(0, y, '#');
            }
            if (Get(w - 1, y) is '.' or ',')
            {
                Set(w - 1, y, '#');
            }
        }
        return t;
    }

    // ---------------- furnishing ----------------

    /// <summary>Free floor tiles: walkable, not an exit, not next to one, no prop yet.</summary>
    public static List<(int X, int Y)> FreeTiles(Store s, Place place)
    {
        var exits = s.Db.Exits.Where(e => e.FromId == place.Id).Select(e => new { e.X, e.Y, e.ToX, e.ToY }).ToList();
        var props = s.Db.Props.Where(p => p.PlaceId == place.Id).Select(p => new { p.X, p.Y }).AsEnumerable().Select(p => (p.X, p.Y)).ToHashSet();
        var free = new List<(int, int)>();
        for (var y = 1; y < place.Height - 1; y++)
        {
            for (var x = 1; x < place.Width - 1; x++)
            {
                if (Tile(place, x, y) is '.' or ',' && !props.Contains((x, y)) && exits.All(e => Math.Abs(e.X - x) + Math.Abs(e.Y - y) > 2))
                {
                    free.Add((x, y));
                }
            }
        }
        return free;
    }

    static void Furnish(Store s, Place place, PlaceTemplate t, Rng rng)
    {
        if (t.Id is "shop" or "bar" or "clinic" or "corp_lobby")
        {
            // a counter across the back of the room, with a gap to walk round
            for (var x = 2; x < place.Width - 4; x++)
            {
                if (Tile(place, x, 3) is '.' or ',')
                {
                    AddProp(s, place, x, 3, "counter");
                }
            }
        }
        foreach (var (kind, count) in t.Props)
        {
            for (var i = 0; i < count; i++)
            {
                var free = FreeTiles(s, place);
                if (free.Count == 0)
                {
                    return;
                }
                var (x, y) = rng.Pick(free);
                if (kind == "sign")
                {
                    // signs hang on walls: find the wall above
                    while (y > 0 && Tile(place, x, y) is '.' or ',')
                    {
                        y--;
                    }
                }
                AddProp(s, place, x, y, kind);
            }
        }
    }

    public static Prop AddProp(Store s, Place place, int x, int y, string kind, int? thingId = null) =>
        s.Add(new Prop
        {
            PlaceId = place.Id,
            X = x,
            Y = y,
            Kind = kind,
            ThingId = thingId,
        });

    static void Populate(Store s, Place place, PlaceTemplate t, Rng rng)
    {
        var heat = s.Db.Factions.Where(f => f.Id == s.Game.AttackerCorpId).Select(f => f.Heat).FirstOrDefault();
        // once the ruin plot's worm is in, the executive floors' alarms answer to the player: their guards are no more
        // wary than the lobby's (which is still a firefight once the bounty is high enough)
        var wormed = t.Id == "corp_floor" && s.Db.Quests.Any(q => q.Vector == "ruin" && q.Stage == 2 && q.State == "done");
        foreach (var spawn in t.People)
        {
            if (!rng.Chance(spawn.Chance))
            {
                continue;
            }
            for (var i = 0; i < spawn.Count; i++)
            {
                var free = FreeTiles(s, place);
                if (free.Count == 0)
                {
                    return;
                }
                var (x, y) = spawn.Role == "shopkeeper" ? (Math.Min(place.Width - 3, 3 + i), 2) : rng.Pick(free);
                var faction = spawn.Faction switch
                {
                    "attacker" => s.Game.AttackerCorpId,
                    "gang" => FactionGen.Gang(s)?.Id,
                    "police" => s.Db.Factions.Where(f => f.Type == "police").Select(f => (int?)f.Id).FirstOrDefault(),
                    _ => null,
                };
                var stance = spawn.Faction != "attacker" ? spawn.Stance : heat >= 3 ? "hostile" : wormed ? "calm" : spawn.Stance;
                var occupation = spawn.Occupation == "resident" ? Book.Current.Text.Expand("#occupation#", rng) : spawn.Occupation;
                var person = PersonGen.Create(s, rng.Fork("person", spawn.Occupation, i), occupation, spawn.Role, place.Id, x + 0.5f, y + 0.5f, faction,
                    tier: spawn.Faction == "attacker" ? 1 : 0, stance: stance);
                if (spawn.Role == "shopkeeper")
                {
                    Stock(s, person, place, rng.Fork("stock"));
                }
            }
        }
        // sometimes two of the people here know each other
        var here = s.Db.People.Where(p => p.PlaceId == place.Id).Select(p => p.Id).ToList();
        if (here.Count >= 2 && rng.Chance(0.5))
        {
            RelationshipGen.Bond(s, here[0], here[1], rng.Fork("bond"));
        }
    }

    static void Stock(Store s, Person keeper, Place place, Rng rng)
    {
        var kind = place.Template switch
        {
            "bar" => "noodle bar",
            "clinic" => "chop clinic",
            _ => rng.Pick(ShopStock.Keys.ToList()),
        };
        s.Add(new Fact
        {
            SubjectId = place.Id,
            Predicate = "is",
            Text = $"{s.NameOf(place.Id)} is {Book.Current.Text.Expand($"#k.a#", rng, new Dictionary<string, string> { ["k"] = kind })} run by {s.NameOf(keeper.Id)}.",
            Revealed = true,
            At = s.Clock,
        });
        ItemGen.Loot(s, rng, ShopStock[kind], rng.Range(6, 11), keeper.Id, "stock");
    }

    /// <summary>Puts quest targets that were waiting for a place of this template into it.</summary>
    static void PlacePending(Store s, Place place, Rng rng)
    {
        var waiting = s.Db.Quests.Where(q => q.Pending == place.Template && (q.State == "offered" || q.State == "active") && s.Db.Places.Count >= q.After).ToList();
        foreach (var quest in waiting)
        {
            var free = FreeTiles(s, place);
            // a delivery waits on whoever it goes to; everything else on its target
            if (free.Count == 0 || (quest.Goal == "deliver" ? quest.GiverId : quest.TargetId) is not { } target)
            {
                continue;
            }
            var (x, y) = rng.Pick(free);
            var thing = s.Thing(target);
            switch (thing.Kind)
            {
                case "person":
                    var person = s.Person(target);
                    var hostile = quest.Goal == "kill";
                    var tier = person.Role == "boss" ? 3 : 2;
                    PersonGen.Embody(s, person.Id, rng.Fork("embody"), person.Role, place.Id, x + 0.5f, y + 0.5f, tier, hostile ? "hostile" : "calm");
                    // the attacker is watching the revenge plot's witness, and has hunters waiting where it ends
                    for (var i = 0; i < (hostile || quest.Vector == "" ? 0 : quest.Goal == "deliver" ? 3 : 2); i++)
                    {
                        var spot = rng.Pick(FreeTiles(s, place));
                        PersonGen.Create(s, rng.Fork("watch", i), "enforcer", "squad", place.Id, spot.X + 0.5f, spot.Y + 0.5f, s.Game.AttackerCorpId, 1, "hostile");
                    }
                    if (hostile && tier >= 3)
                    {
                        // a boss brings a bodyguard (a lieutenant has the gang around them already)
                        var spot = rng.Pick(FreeTiles(s, place));
                        PersonGen.Create(s, rng.Fork("escort", 0), "enforcer", "squad", place.Id, spot.X + 0.5f, spot.Y + 0.5f, person.FactionId, 1, "hostile");
                    }
                    break;
                case "item":
                    if (place.Template is "plaza" or "alley")
                    {
                        // someone is carrying it
                        var carrier = PersonGen.Create(s, rng.Fork("carrier"), place.Template == "plaza" ? "security guard" : "courier", "squad",
                            place.Id, x + 0.5f, y + 0.5f, s.Game.AttackerCorpId, 1, "calm");
                        s.Put(s.Thing(carrier.Id) with { Importance = 2, Known = true });
                        Inventory.Stow(s, s.Db.Items.Single(i => i.Id == target), carrier.Id);
                    }
                    else
                    {
                        var crate = AddProp(s, place, x, y, "crate", s.NewThing("prop", "Dead Drop", rng.Next(), 1).Id);
                        Inventory.Stow(s, s.Db.Items.Single(i => i.Id == target), crate.ThingId!.Value, "prop");
                        // the attacker has the revenge plot's drops staked out
                        for (var i = 0; i < (quest.Vector == "" ? 0 : 2); i++)
                        {
                            var spot = rng.Pick(FreeTiles(s, place));
                            PersonGen.Create(s, rng.Fork("watch", i), "enforcer", "squad", place.Id, spot.X + 0.5f, spot.Y + 0.5f, s.Game.AttackerCorpId, 1, "hostile");
                        }
                    }
                    break;
                default:
                    AddProp(s, place, x, y, "terminal", target);
                    break;
            }
            s.Put(quest with { Pending = "" });
        }
    }
}
