using Inheritance.Tools;

namespace Inheritance.Baker;

/// <summary>
/// A bot that plays whole games through the game's own systems (setup, place generation, the director, quests,
/// combat, shops, conversation, hacking, locks), standing in for the explore scene: positions are reduced to a
/// distance along a line, and every rule and roll is the real one. It plays one run per build and prints what
/// happened, for balancing. Usage: Baker "" playtest [seed]
/// </summary>
public static class Playtest
{
    sealed record Build(string Name, Sheet Sheet, string[] Loadout);

    /// <summary>Someone in a fight: their numbers, their place on the line, and how they are doing.</summary>
    sealed class Body
    {
        public required int Id;
        public required string Name;
        public required string Side;
        public required Sheet Sheet;
        public required Vitals Vitals;
        public required Kit Kit;
        public required float X;
        public required float Speed;
        public required string Role;
        public Order Order = new("attack");
        public int Aim;
        public Body? Target;
        public int Fleeing;
    }

    /// <summary>What happened in one run.</summary>
    sealed class Tally
    {
        public string Result = "timeout";
        public string Vector = "";
        public int Stages;
        public int Places;
        public int Fights;
        public int FightSeconds;
        public double Hours;
        public int Shots;
        public int Hits;
        public int EnemyShots;
        public int EnemyHits;
        public int Dealt;
        public int Taken;
        public int Downs;
        public int DroneLosses;
        public int Kills;
        public int Fled;
        public int Escapes;
        public int Rested;
        public int Heals;
        public int Locks;
        public int LocksOpened;
        public int Hacks;
        public int HacksDone;
        public int Talks;
        public int TalksWon;
        public int Haggles;
        public int HagglesWon;
        public int Spent;
        public int Earned;
        public int Threats;
        public int MaxHeat;
        public readonly List<string> Log = [];
    }

    static Book B => Book.Current;

    public static void Run(string assets, int seed, bool squads = false, int batches = 1)
    {
        var builds = new[]
        {
            new Build("Gunslinger", new Sheet().WithStat("reflex", 60).WithStat("mind", 35).WithSkill("guns_pistol", 5).WithSkill("lockpicking", 2)
                .WithTrait("vow_revenge", 1).WithTrait("smartlink", 1).WithTrait("wealth", 1).WithTrait("combat_reflexes", 1).WithTrait("bad_temper", 1)
                .WithSkill("first_aid", 2).WithSkill("stealth", 1), ["pistol", "jacket", "medkit", "medkit"]),
            new Build("Bruiser", new Sheet().WithStat("body", 65).WithStat("reflex", 50).WithStat("mind", 30).WithSkill("sword", 5).WithSkill("brawling", 3)
                .WithTrait("vow_revenge", 1).WithTrait("cyber_arm", 1).WithTrait("tough", 2).WithTrait("wealth", 1).WithTrait("bloodlust", 1).WithTrait("impulsive", 1)
                .WithSkill("intimidation", 2), ["katana", "jacket", "medkit", "holdout"]),
            new Build("Talker", new Sheet().WithStat("nerve", 65).WithStat("mind", 45).WithStat("body", 35).WithSkill("diplomacy", 4).WithSkill("fast_talk", 3)
                .WithSkill("guns_pistol", 2).WithSkill("merchant", 3).WithTrait("vow_revenge", 1).WithTrait("voice", 1).WithTrait("charisma", 2)
                .WithTrait("wealth", 2).WithTrait("code_of_honor", 1), ["holdout", "suit", "medkit", "medkit"]),
            new Build("Netrunner", new Sheet().WithStat("mind", 65).WithStat("reflex", 45).WithStat("body", 35).WithSkill("hacking", 5).WithSkill("electronics", 2)
                .WithSkill("guns_pistol", 2).WithSkill("lockpicking", 3).WithTrait("vow_revenge", 1).WithTrait("neural_jack", 1).WithTrait("wealth", 2)
                .WithTrait("greed", 1).WithTrait("ally_drone", 1), ["holdout", "deck", "medkit", "lockpicks"]),
            new Build("Balanced", new Sheet().WithStat("reflex", 50).WithStat("body", 45).WithStat("mind", 45).WithSkill("guns_pistol", 3).WithSkill("first_aid", 2)
                .WithSkill("diplomacy", 2).WithSkill("lockpicking", 2).WithSkill("hacking", 1).WithTrait("vow_revenge", 1).WithTrait("wealth", 1)
                .WithTrait("ally_drone", 1).WithTrait("sense_of_duty", 1), ["pistol", "suit", "medkit"]),
        };
        var tuning = new Tuning();
        if (squads)
        {
            var scenarios = new (string Name, (string Occupation, int Tier)[] Foes)[]
            {
                ("kill squad", [("enforcer", 1), ("enforcer", 1)]),
                ("hideout", [("enforcer", 2), ("enforcer", 1), ("ganger", 0)]),
                ("exec floor", [("executive", 3), ("enforcer", 1), ("security guard", 1)]),
                ("exec + 2", [("executive", 3), ("enforcer", 1), ("security guard", 1), ("security guard", 1)]),
            };
            foreach (var (name, foes) in scenarios)
            {
                Console.WriteLine($"{name,-11}{"won%",6}{"ran%",6}{"dead%",6}{"down%",6}{"hp left%",9}{"secs",6}{"hit%",6}{"foe%",6}");
                foreach (var build in builds)
                {
                    Squads(assets, build, seed, tuning, foes);
                }
            }
            return;
        }
        if (batches > 1)
        {
            // many runs per build, summed up: win rate and averages
            Console.WriteLine($"{"build",-11}{"won%",6}{"dead%",6}{"stages",7}{"hours",6}{"places",7}{"fights",7}{"ran",5}{"downs",6}{"drones",7}{"heat",5}{"squads",7}{"vectors",30}");
            foreach (var (build, n) in builds.Select((b, n) => (b, n)))
            {
                var runs = Enumerable.Range(0, batches).Select(k => Play(assets, build, seed + k * 10 + n, tuning)).ToList();
                double Avg(Func<Tally, double> f) => runs.Average(f);
                var vectors = string.Join(" ", runs.GroupBy(r => r.Vector).Select(g => $"{g.Key}:{g.Count(r => r.Result == "won")}/{g.Count()}"));
                Console.WriteLine($"{build.Name,-11}{runs.Count(r => r.Result == "won") * 100 / batches,6}{runs.Count(r => r.Result == "dead") * 100 / batches,6}"
                    + $"{Avg(r => r.Stages),7:0.0}{Avg(r => r.Hours),6:0}{Avg(r => r.Places),7:0}{Avg(r => r.Fights),7:0}{Avg(r => r.Escapes),5:0}{Avg(r => r.Downs),6:0.0}"
                    + $"{Avg(r => r.DroneLosses),7:0.0}{Avg(r => r.MaxHeat),5:0.0}{Avg(r => r.Threats),7:0.0}{vectors,30}");
            }
            return;
        }
        var tallies = new List<(Build, Tally)>();
        for (var i = 0; i < builds.Length; i++)
        {
            var build = builds[i];
            var points = build.Sheet.Points(B);
            var cost = build.Loadout.Sum(id => B.Items[id].Cost);
            if (points > tuning.StartPoints || build.Sheet.FlawPoints(B) < tuning.FlawLimit || cost > Setup.Budget(build.Sheet, tuning))
            {
                Console.WriteLine($"{build.Name}: not a legal heir ({points} points, flaws {build.Sheet.FlawPoints(B)}, loadout {cost}¢)");
            }
            var tally = Play(assets, build, seed + i, tuning);
            tallies.Add((build, tally));
            Console.WriteLine($"--- {build.Name} (seed {seed + i}) ---");
            foreach (var line in tally.Log.TakeLast(14))
            {
                Console.WriteLine("  " + line);
            }
        }
        Console.WriteLine();
        Console.WriteLine($"{"build",-11}{"result",-9}{"vector",-9}{"stg",4}{"hrs",5}{"plc",5}{"fgt",5}{"s/f",5}{"hit%",6}{"foe%",6}{"dealt",6}{"taken",6}{"down",5}{"drn",4}{"heal",5}{"lock",7}{"hack",7}{"talk",7}{"hagl",6}{"heat",5}{"¢spent",7}");
        foreach (var (build, t) in tallies)
        {
            Console.WriteLine($"{build.Name,-11}{t.Result,-9}{t.Vector,-9}{t.Stages,4}{t.Hours,5:0}{t.Places,5}{t.Fights,5}"
                + $"{(t.Fights == 0 ? 0 : t.FightSeconds / t.Fights),5}"
                + $"{Pct(t.Hits, t.Shots),6}{Pct(t.EnemyHits, t.EnemyShots),6}{t.Dealt,6}{t.Taken,6}{t.Downs,5}{t.DroneLosses,4}{t.Heals,5}"
                + $"{$"{t.LocksOpened}/{t.Locks}",7}{$"{t.HacksDone}/{t.Hacks}",7}{$"{t.TalksWon}/{t.Talks}",7}{$"{t.HagglesWon}/{t.Haggles}",6}{t.MaxHeat,5}{t.Spent,7}");
        }
    }

    /// <summary>200 fights against a fresh set of foes, each starting healthy with the starting loadout.</summary>
    static void Squads(string assets, Build build, int seed, Tuning tuning, (string Occupation, int Tier)[] foes)
    {
        var dice = new Dice(seed);
        var s = new Store(Files.World(assets));
        Setup.Begin(s, new Hero(build.Name, build.Sheet, new Look(0, 0, 0, 0, 0, 0, -1), build.Loadout), seed * 7919L, tuning);
        Setup.Start(s);
        var playerId = s.Game.PlayerId;
        var party = s.Db.People.Where(p => p.Role is "player" or "drone").Select(p => p.Id).ToList();
        var kit = s.Db.Items.Where(i => party.Contains(i.HolderId ?? 0)).ToList();
        int won = 0, dead = 0, down = 0, ran = 0, seconds = 0, left = 0;
        var t = new Tally();
        const int fights = 200;
        for (var i = 0; i < fights; i++)
        {
            foreach (var id in party)
            {
                s.Put(s.Person(id) with
                {
                    Alive = true,
                    Injury = 0,
                    PlaceId = s.Game.PlaceId,
                });
            }
            s.PutRange(kit);
            foreach (var old in s.Db.People.Where(p => p.Role is "squad" or "boss" && p.PlaceId == s.Game.PlaceId).ToList())
            {
                s.Put(old with { PlaceId = null });
            }
            var rng = new Rng((ulong)(seed * 1000 + i));
            for (var k = 0; k < foes.Length; k++)
            {
                var foe = PersonGen.Create(s, rng.Fork("squad", k), foes[k].Occupation, "squad", s.Game.PlaceId, 5, 5, s.Game.AttackerCorpId, tier: foes[k].Tier, stance: "hostile");
                s.Put(foe with { Role = foes[k].Tier >= 3 ? "boss" : "squad" });
            }
            var downs = t.Downs;
            var escapes = t.Escapes;
            var place = s.Game.PlaceId;
            seconds += Fight(s, dice, t, tuning);
            var me = s.Person(playerId);
            dead += me.Alive ? 0 : 1;
            down += t.Downs > downs ? 1 : 0;
            ran += t.Escapes > escapes ? 1 : 0;
            won += me.Alive && t.Escapes == escapes && Hostiles(s).Count == 0 ? 1 : 0;
            s.Put(s.Game with { PlaceId = place });
            left += me.Alive ? 100 - me.Injury * 100 / me.Sheet.Value(B, "hp") : 0;
        }
        Console.WriteLine($"{build.Name,-11}{won * 100 / fights,6}{ran * 100 / fights,6}{dead * 100 / fights,6}{down * 100 / fights,6}{left / Math.Max(1, fights - dead),9}{seconds / fights,6}{Pct(t.Hits, t.Shots),6}{Pct(t.EnemyHits, t.EnemyShots),6}");
    }

    static string Pct(int a, int b) => b == 0 ? "-" : $"{a * 100 / b}";

    /// <summary>One whole game with one build: until victory, death or three days have passed.</summary>
    static Tally Play(string assets, Build build, int seed, Tuning tuning)
    {
        var t = new Tally();
        var dice = new Dice(seed);
        var s = new Store(Files.World(assets));
        Setup.Begin(s, new Hero(build.Name, build.Sheet, new Look(0, 0, 0, 0, 0, 0, -1), build.Loadout), seed * 7919L, tuning);
        Setup.Start(s);
        var player = s.Game.PlayerId;
        var visited = new HashSet<int>();
        var lastPlace = -1;
        for (var step = 0; step < 900 && s.Game.Clock < 72 * 60; step++)
        {
            var here = s.Game.PlaceId;
            if (visited.Add(here))
            {
                t.Places++;
            }
            if (here != lastPlace)
            {
                Beats(s, dice, true, tuning, t);
                lastPlace = here;
            }
            // fights first: anyone hostile and standing here
            if (Hostiles(s).Count > 0)
            {
                t.FightSeconds += Fight(s, dice, t, tuning);
                if (!s.Person(player).Alive)
                {
                    t.Result = "dead";
                    t.Log.Add($"{Hours(s)} died in {s.NameOf(here)}");
                    break;
                }
            }
            Errands(s, build, dice, t, tuning);
            if (Hostiles(s).Count > 0)
            {
                continue;
            }
            Quests.Check(s);
            if (Director.Victory(s) is { } ending)
            {
                t.Result = "won";
                t.Log.Add($"{Hours(s)} WON: {ending}");
                break;
            }
            Advance(s, 4);
            Beats(s, dice, false, tuning, t);
            if (Hostiles(s).Count > 0)
            {
                continue;
            }
            // hurt: rest up before going on (natural healing), as a careful player would
            var me = s.Person(player);
            if (me.Injury * 100 / me.Sheet.Value(B, "hp") > 25)
            {
                t.Rested += 30;
                Advance(s, 30);
                continue;
            }
            Move(s, dice, t);
        }
        var revenge = s.Db.Quests.Where(q => q.Vector != "").ToList();
        if (Environment.GetEnvironmentVariable("PLAYTEST_DEBUG") is not null)
        {
            foreach (var q in revenge)
            {
                var target = q.TargetId is { } tid ? s.Db.People.FirstOrDefault(p => p.Id == tid) : null;
                Console.WriteLine($"  quest {q.Title} {q.State} goal={q.Goal} pending='{q.Pending}' target place={target?.PlaceId} out={(target is null ? "" : Quests.Out(target))} stance={target?.Stance}");
            }
            Console.WriteLine($"  places by template: {string.Join(", ", s.Db.Places.GroupBy(p => p.Template).Select(g => $"{g.Key}={g.Count()}"))}");
            Console.WriteLine($"  open exits: {string.Join(", ", s.Db.Exits.Where(e => e.ToId == null).GroupBy(e => e.Template).Select(g => $"{g.Key}={g.Count()}"))}");
        }
        t.Vector = s.Director.Vector;
        t.Stages = revenge.Count(q => q.State == "done");
        t.Hours = s.Game.Clock / 60;
        t.Log.Add($"{Hours(s)} end: {t.Result}, {t.Stages} stages of {t.Vector}, rested {t.Rested / 60} h, escaped {t.Escapes} fights, {t.Fights} fights averaging {(t.Fights == 0 ? 0 : t.FightSeconds / t.Fights)} s, "
            + $"{s.Person(player).Money}¢ left");
        return t;
    }

    static string Hours(Store s) => $"[{(int)(s.Game.Clock / 60):00}:{(int)(s.Game.Clock % 60):00}]";

    /// <summary>Lets game time pass: the clock moves on and the party mends as the scene's natural healing would.</summary>
    static void Advance(Store s, double minutes)
    {
        var every = new Tuning().HealMinutes;
        var before = s.Game.Clock;
        s.Put(s.Game with { Clock = before + minutes });
        var heal = (int)(Math.Floor((before + minutes) / every) - Math.Floor(before / every));
        foreach (var p in s.Db.People.Where(p => p.PlaceId == s.Game.PlaceId && p.Alive && p.Injury > 0 && p.Role is "player" or "drone").ToList())
        {
            s.Put(p with { Injury = Math.Max(0, p.Injury - heal) });
        }
    }

    static List<Person> Hostiles(Store s) =>
        [.. s.Db.People.Where(p => p.PlaceId == s.Game.PlaceId && p.Alive && p.Stance == "hostile" && !Quests.Out(p))];

    static void Beats(Store s, Dice dice, bool arrival, Tuning tuning, Tally t)
    {
        foreach (var beat in Director.Tick(s, dice, arrival, tuning))
        {
            if (beat.Kind is "plot" or "threat" or "heat")
            {
                t.Log.Add($"{Hours(s)} {beat.Kind}: {Cut(beat.Message)}");
            }
            t.Threats += beat.Kind == "threat" ? 1 : 0;
        }
        t.MaxHeat = Math.Max(t.MaxHeat, s.Faction(s.Game.AttackerCorpId).Heat);
    }

    static string Cut(string text) => text.Length > 110 ? text[..110] + "…" : text;

    // ---------------- combat ----------------

    static Body ToBody(Store s, Person p, float x)
    {
        var weapon = Inventory.Weapon(s, p.Id);
        var hp = p.Sheet.Value(B, "hp");
        var side = p.Role is "player" or "drone" ? "ally" : "hostile";
        var enc = p.Sheet.Encumbrance(B, Inventory.Weight(s, p.Id));
        return new Body
        {
            Id = p.Id,
            Name = s.NameOf(p.Id),
            Side = side,
            Sheet = p.Sheet,
            Vitals = new Vitals(hp - p.Injury, hp, Down: hp - p.Injury <= 0 && p.Role != "player"),
            Kit = new Kit(weapon?.Def, weapon?.Item.Id ?? 0, weapon?.Item.Shots ?? 0, Inventory.Armor(s, p.Id, "body"), Inventory.Armor(s, p.Id, "head"), 0),
            X = x,
            Speed = p.Sheet.Move(B, enc) * new Tuning().WalkScale,
            Role = p.Role,
        };
    }

    static Fighter ToFighter(Body b) => new(b.Name, b.Sheet, b.Vitals, b.Kit, b.Order, b.Aim, new System.Numerics.Vector2(b.X, 0));

    /// <summary>One fight in the current place, second by second, the way the explore scene runs it. Returns its length.</summary>
    static int Fight(Store s, Dice dice, Tally t, Tuning tuning)
    {
        t.Fights++;
        var party = s.Db.People.Where(p => p.PlaceId == s.Game.PlaceId && p.Alive && p.Role is "player" or "drone")
            .Select((p, i) => ToBody(s, p, i * 0.6f)).ToList();
        var foes = Hostiles(s).Select(p => ToBody(s, p, (float)dice.Range(5, 14))).ToList();
        var everyone = party.Concat(foes).ToList();
        var player = party.First(b => b.Role == "player");
        var seconds = 0;
        var startHp = player.Vitals.HP;
        var escaped = false;
        for (; seconds < 300; seconds++)
        {
            if (!foes.Any(f => f.Vitals.Active && f.Fleeing == 0) || player.Vitals.Dead || escaped)
            {
                break;
            }
            foreach (var b in everyone.Where(b => !b.Vitals.Dead).OrderByDescending(b => Combat.Initiative(b.Sheet, B, dice)).ToList())
            {
                b.Vitals = Combat.Recover(ToFighter(b), B, dice);
                if (!b.Vitals.Active)
                {
                    continue;
                }
                if (b.Fleeing > 0 && b.Side == "hostile")
                {
                    b.Fleeing++;
                    continue;
                }
                if (b.Kit.Reloading > 0)
                {
                    b.Kit = b.Kit with
                    {
                        Reloading = b.Kit.Reloading - 1,
                        Shots = b.Kit.Reloading == 1 ? b.Kit.Weapon?.Weapon?.Shots ?? 0 : b.Kit.Shots,
                    };
                    continue;
                }
                var enemies = b.Side == "ally" ? foes.Where(f => f.Fleeing == 0).ToList() : party;
                // AI, as in the scene: hostiles may break and run when badly hurt; everyone takes the nearest standing enemy
                if (b.Side == "hostile" && b.Vitals.HP < b.Vitals.MaxHP / 3 && b.Role != "boss" && dice.Chance(0.35))
                {
                    b.Fleeing = 1;
                    continue;
                }
                var target = b.Target is { Vitals.Active: true } current && enemies.Contains(current) ? current
                    : enemies.Where(e => e.Vitals.Active).OrderBy(e => Math.Abs(e.X - b.X)).FirstOrDefault()
                    ?? (b.Side == "hostile" ? enemies.Where(e => e.Vitals.Down && !e.Vitals.Dead).OrderBy(e => Math.Abs(e.X - b.X)).FirstOrDefault() : null);
                b.Target = target;
                if (target is null)
                {
                    continue;
                }
                if (b.Role == "player" && b.Vitals.HP * 100 / b.Vitals.MaxHP < 40 && Heal(s, b, dice) > 0)
                {
                    t.Heals++;
                    continue;
                }
                // losing: hurt with nothing to heal, or left alone against more than one; run for the door (two seconds away)
                var alone = party.Count(p => p.Vitals.Active) == 1 && foes.Count(f => f.Vitals.Active && f.Fleeing == 0) > 1;
                if (b.Role == "player" && (b.Vitals.HP * 100 / b.Vitals.MaxHP < 30 || alone))
                {
                    b.Fleeing++;
                    if (b.Fleeing >= 3)
                    {
                        escaped = true;
                    }
                    continue;
                }
                var w = Combat.WeaponOf(b.Kit);
                var distance = Math.Abs(target.X - b.X);
                var want = w.Ranged ? Math.Min(w.Range, 8) : 1.1f;
                if (distance > want)
                {
                    var step = Math.Min(b.Speed, distance - want + 0.2f);
                    b.X += Math.Sign(target.X - b.X) * step;
                    distance = Math.Abs(target.X - b.X);
                }
                var aimNow = w.Ranged && b.Aim == 0 && (b.Side == "hostile" ? dice.Chance(0.3) : distance > w.Range);
                if (aimNow)
                {
                    b.Aim = 1;
                    continue;
                }
                b.Order = new Order(b.Side == "hostile" && b.Role != "boss" && dice.Chance(0.2) ? "all_out_attack" : "attack");
                var a = ToFighter(b);
                var d = ToFighter(target);
                if (!Combat.InRange(a, d))
                {
                    continue;
                }
                var wasDown = target.Vitals.Down;
                var outcome = Combat.Attack(a, d, B, dice);
                b.Kit = outcome.Attacker;
                b.Aim = 0;
                if (outcome.Log.Count > 0 && outcome.Log[0].Contains("out of ammo"))
                {
                    continue;
                }
                var dealt = target.Vitals.HP - outcome.Defender.HP;
                target.Vitals = outcome.Defender;
                if (b.Side == "ally")
                {
                    t.Shots += b.Role == "player" ? 1 : 0;
                    t.Hits += b.Role == "player" && outcome.Hit ? 1 : 0;
                    t.Dealt += dealt;
                }
                else
                {
                    t.EnemyShots++;
                    t.EnemyHits += outcome.Hit ? 1 : 0;
                    t.Taken += target.Role == "player" ? dealt : 0;
                }
                if (!wasDown && target.Vitals.Down)
                {
                    if (target.Side == "hostile")
                    {
                        Entropy.Record(s, "violence", target.Vitals.Dead ? 1 : 0.5f, $"downed {target.Name}");
                        if (s.Person(target.Id).FactionId == s.Game.AttackerCorpId)
                        {
                            Entropy.Record(s, "exposure", 0.5f, "fought the attacker's people");
                        }
                    }
                    else if (target.Role == "player")
                    {
                        t.Downs++;
                    }
                }
            }
        }
        // the aftermath, as AfterCombat and Flush write it
        foreach (var b in everyone)
        {
            var p = s.Person(b.Id);
            if (b.Fleeing > 0 && b.Side == "hostile")
            {
                t.Fled++;
                Entropy.Record(s, "mercy", 1, $"let {b.Name} escape");
                Emotions.Push(s, b.Id, s.Game.PlayerId, Feeling.Fear, 4);
                s.Put(p with
                {
                    PlaceId = null,
                    Stance = "calm",
                    Injury = b.Vitals.MaxHP - b.Vitals.HP,
                });
                if (p.PlaceId is { } fled)
                {
                    Quests.Escaped(s, b.Id, fled, p.X, p.Y);
                }
                continue;
            }
            var revive = b.Side == "ally" && b.Vitals.Down && !b.Vitals.Dead;
            t.DroneLosses += b.Role == "drone" && b.Vitals.Dead ? 1 : 0;
            t.Kills += b.Side == "hostile" && b.Vitals.Dead ? 1 : 0;
            s.Put(p with
            {
                Alive = !b.Vitals.Dead,
                Injury = revive ? Math.Min(b.Vitals.MaxHP - 1, b.Vitals.MaxHP - b.Vitals.HP) : Math.Max(0, b.Vitals.MaxHP - b.Vitals.HP),
            });
            if (b.Kit.WeaponItem != 0 && s.Db.Items.SingleOrDefault(i => i.Id == b.Kit.WeaponItem) is { } weapon)
            {
                s.Put(weapon with { Shots = b.Kit.Shots });
            }
        }
        Advance(s, seconds / 60.0 + (player.Vitals.Down && !player.Vitals.Dead ? 30 : 0));
        Quests.Check(s);
        if (escaped)
        {
            // out through the nearest door, with whoever is still standing; the hostiles keep the room
            t.Escapes++;
            Entropy.Record(s, "stealth", 0.5f, "fled a fight");
            var exit = s.Db.Exits.Where(e => e.FromId == s.Game.PlaceId && e.ToId != null && !e.Locked).OrderBy(_ => dice.Unit()).FirstOrDefault();
            if (exit is not null)
            {
                Travel(s, exit, dice, t);
            }
        }
        if ((t.Fights <= 3 || player.Vitals.Dead) && t.Fights < 100)
        {
            t.Log.Add($"{Hours(s)} fight in {s.NameOf(s.Game.PlaceId)}: {party.Count} vs {foes.Count} ({string.Join(", ", foes.Select(f => s.Person(f.Id).Occupation).Distinct())}),"
                + $" {seconds} s, HP {startHp}→{player.Vitals.HP}/{player.Vitals.MaxHP}");
        }
        return seconds;
    }

    /// <summary>Uses the best healing item in someone's pack, as the scene's Heal does. Returns HP healed (0 if none).</summary>
    static int Heal(Store s, Body b, Dice dice)
    {
        var item = Inventory.Held(s, b.Id, "pack").Where(i => B.Items[i.DefId].Use?.Heal is not null)
            .OrderByDescending(i => Damage.Parse(B.Items[i.DefId].Use!.Heal!).Average).FirstOrDefault();
        if (item is null)
        {
            return 0;
        }
        var use = B.Items[item.DefId].Use!;
        var heal = Damage.Parse(use.Heal!).Roll(dice);
        if (use.Skill is { } skill && Rolls.Test(b.Sheet, B, skill, 0, dice).Success)
        {
            heal += 3;
        }
        heal = Math.Max(1, heal + (b.Sheet.Has("addiction") && item.DefId == "stim" ? 2 : 0));
        var hp = Math.Min(b.Vitals.MaxHP, b.Vitals.HP + heal);
        var gained = hp - b.Vitals.HP;
        b.Vitals = b.Vitals with
        {
            HP = hp,
            Down = b.Vitals.Down && hp <= 0,
        };
        s.Remove(item);
        return Math.Max(1, gained);
    }

    // ---------------- between fights ----------------

    /// <summary>Everything worth doing in this place: loot the fallen, heal, quest targets, shops, the doc, terminals, talking.</summary>
    static void Errands(Store s, Build build, Dice dice, Tally t, Tuning tuning)
    {
        var playerId = s.Game.PlayerId;
        var here = s.Game.PlaceId;
        var hp = s.Person(playerId).Sheet.Value(B, "hp");

        // loot the fallen: healing, money, ammo-free better weapons, and quest items
        var questItems = s.Db.Quests.Where(q => q.State == "active" && q.TargetId is not null).Select(q => q.TargetId!.Value).ToHashSet();
        var skills = s.Person(playerId).Sheet;
        foreach (var body in s.Db.People.Where(p => p.PlaceId == here && p.Role is not ("player" or "drone") && Quests.Out(p)).ToList())
        {
            foreach (var item in Inventory.Held(s, body.Id).Where(i => questItems.Contains(i.Id) || B.Items[i.DefId].Kind is "consumable" or "money").ToList())
            {
                Inventory.Stow(s, item, playerId);
            }
            // better armour, and a better gun or blade the heir can use, straight off the body
            foreach (var item in Inventory.Held(s, body.Id).ToList())
            {
                var def = B.Items[item.DefId];
                var better = def.Armor is { } armor && armor.Value > Inventory.Armor(s, playerId, armor.Slot)
                    || def.Weapon is { } w && skills.Value(B, w.Skill) * Damage.Parse(w.Damage).Average * w.Burst
                        > (Inventory.Weapon(s, playerId) is { } mine ? skills.Value(B, mine.Def.Weapon!.Skill) * Damage.Parse(mine.Def.Weapon.Damage).Average * mine.Def.Weapon.Burst : 0) * 1.15;
                if (better && Inventory.EquipSlotFor(def) is { } slot)
                {
                    Inventory.Equip(s, playerId, item, slot);
                    t.Log.Add($"{Hours(s)} took {def.Name} from {s.NameOf(body.Id)}");
                }
            }
        }
        // quest items dropped on the ground
        foreach (var item in s.Db.Items.Where(i => i.HolderId == here && i.Slot == "ground" && questItems.Contains(i.Id)).ToList())
        {
            Inventory.Stow(s, item, playerId);
        }
        // out of a fight, patch up if hurt
        var me = s.Person(playerId);
        if (me.Injury * 100 / hp > 50)
        {
            var b = ToBody(s, me, 0);
            if (Heal(s, b, dice) > 0)
            {
                t.Heals++;
                s.Put(s.Person(playerId) with { Injury = b.Vitals.MaxHP - b.Vitals.HP });
            }
        }

        foreach (var q in Quests.Active(s))
        {
            switch (q.Goal)
            {
                case "talk" when q.TargetId is { } who && s.Person(who).PlaceId == here && !Quests.Out(s.Person(who)):
                    // the best social skill they have, a few tries
                    var sheet = s.Person(playerId).Sheet;
                    var topic = new[] { ("persuade", "diplomacy"), ("fasttalk", "fast_talk"), ("intimidate", "intimidation") }
                        .OrderByDescending(x => sheet.Value(B, x.Item2)).First().Item1;
                    for (var i = 0; i < 3 && s.Db.Quests.Single(x => x.Id == q.Id).State == "active"; i++)
                    {
                        t.Talks++;
                        t.TalksWon += Conversation.Choose(s, s.Person(who), topic, dice).Text.StartsWith("✓") ? 1 : 0;
                        Advance(s, 1);
                    }
                    break;
                case "fetch" when q.TargetId is { } id:
                    Fetch(s, q, id, dice, t);
                    break;
                case "hack" when q.TargetId is { } thing && s.Db.Props.FirstOrDefault(p => p.ThingId == thing && p.PlaceId == here) is { } terminal:
                    for (var i = 0; i < 4 && q.State == "active" && Hostiles(s).Count == 0; i++)
                    {
                        Hack(s, terminal, dice, t);
                        Advance(s, 2);
                        if (s.Db.Quests.Single(x => x.Id == q.Id).State != "active")
                        {
                            break;
                        }
                    }
                    break;
                case "deliver" when q.GiverId is { } giver && s.Person(giver).PlaceId == here:
                    Conversation.Choose(s, s.Person(giver), $"deliver:{q.Id}", dice);
                    break;
            }
        }
        if (Hostiles(s).Count > 0)
        {
            return;
        }

        // containers: everyone searches; the greedy and the poor most of all
        foreach (var prop in s.Db.Props.Where(p => p.PlaceId == here && !p.Searched && LocationGen.ContainerProps.Contains(p.Kind) && p.Kind != "shelf").ToList())
        {
            var thing = Interest.ThingFor(s, prop);
            var rng = new Rng(Entropy.SeedFor(s, "container", thing));
            var tags = s.Place(here).Template switch
            {
                "clinic" => new[] { "medical" },
                "corp_lobby" or "corp_floor" or "plaza" => ["corp", "tech"],
                "hideout" => ["weapon", "street"],
                _ => ["street", "food"],
            };
            if (prop.Kind != "dumpster" || rng.Chance(0.6))
            {
                ItemGen.Loot(s, rng, tags, prop.Kind == "safe" ? rng.Range(2, 4) : rng.Range(0, 3), thing, "prop");
            }
            if (prop.Kind == "safe")
            {
                ItemGen.Give(s, thing, "credstick", rng.Next(), "prop");
            }
            s.Put(s.Db.Props.Single(p => p.Id == prop.Id) with { Searched = true });
            Entropy.Record(s, "greed", 0.25f, "searched a container");
            foreach (var item in Inventory.Held(s, thing, "prop").Where(i => B.Items[i.DefId].Kind is "consumable" or "money" || questItems.Contains(i.Id)).ToList())
            {
                Inventory.Stow(s, item, playerId);
            }
        }

        // terminals for money, if the build can hack
        foreach (var prop in s.Db.Props.Where(p => p.PlaceId == here && p.Kind == "terminal" && !p.Searched).ToList())
        {
            if (s.Person(playerId).Sheet.Value(B, "hacking", Inventory.ToolBonus(s, playerId, "hacking")) >= 40 && Hostiles(s).Count == 0)
            {
                Hack(s, prop, dice, t);
            }
        }

        // the street doc, the shops
        var people = s.Db.People.Where(p => p.PlaceId == here && p.Alive && p.Stance == "calm" && !Quests.Out(p)).ToList();
        me = s.Person(playerId);
        if (me.Injury > 0 && me.Money >= 400 && people.FirstOrDefault(p => p.Occupation == "street doc") is { } doc)
        {
            Conversation.Choose(s, doc, "heal", dice);
            t.Spent += 200;
        }
        foreach (var keeper in people.Where(p => p.Role == "shopkeeper"))
        {
            Shop(s, keeper, build, dice, t);
        }

        // talkers work the room: win over whoever is here (allies, the giver of the next lead, charm)
        var talk = s.Person(playerId).Sheet.Value(B, "diplomacy");
        foreach (var p in people.Where(p => p.Role != "shopkeeper" && p.Role != "drone" && Emotions.Attitude(s, p.Id, playerId) < 4).Take(talk >= 55 ? 2 : 0))
        {
            t.Talks++;
            var reply = Conversation.Choose(s, p, "persuade", dice);
            t.TalksWon += reply.Text.StartsWith("✓") ? 1 : 0;
            Advance(s, 1);
        }
    }

    /// <summary>A fetch target here: lying in a container, or carried by someone (who then has to be robbed).</summary>
    static void Fetch(Store s, Quest q, int itemId, Dice dice, Tally t)
    {
        var here = s.Game.PlaceId;
        var item = s.Db.Items.SingleOrDefault(i => i.Id == itemId);
        if (item?.HolderId is not { } holder || holder == s.Game.PlayerId)
        {
            return;
        }
        if (s.Db.Props.FirstOrDefault(p => p.ThingId == holder && p.PlaceId == here) is not null)
        {
            Inventory.Stow(s, item, s.Game.PlayerId);
            return;
        }
        if (s.Db.People.FirstOrDefault(p => p.Id == holder && p.PlaceId == here) is { } carrier && !Quests.Out(carrier))
        {
            // a fast talker tries to get it handed over; otherwise, or if that fails, it's taken by force
            var talk = s.Person(s.Game.PlayerId).Sheet.Value(B, "fast_talk");
            if (talk >= 50)
            {
                t.Talks++;
                var mine = talk + Emotions.Attitude(s, carrier.Id, s.Game.PlayerId) * 2;
                if (Rolls.Contest(mine, carrier.Sheet.Value(B, "mind"), dice) > 0)
                {
                    t.TalksWon++;
                    Entropy.Record(s, "charm", 1, "talked them out of it");
                    Inventory.Stow(s, item, s.Game.PlayerId);
                    return;
                }
            }
            Entropy.Record(s, "violence", 2, $"attacked {s.NameOf(carrier.Id)}");
            foreach (var p in s.Db.People.Where(p => p.PlaceId == here && p.Alive && p.Stance == "calm"
                && (p.Id == carrier.Id || (carrier.FactionId is not null && p.FactionId == carrier.FactionId) || p.Role == "guard")).ToList())
            {
                s.Put(p with { Stance = "hostile" });
            }
        }
    }

    /// <summary>The scene's Hack: a roll against Hacking (with tools); failing in corporate space trips the alarm.</summary>
    static void Hack(Store s, Prop prop, Dice dice, Tally t)
    {
        var playerId = s.Game.PlayerId;
        var player = s.Person(playerId);
        var thing = Interest.ThingFor(s, prop);
        var skill = player.Sheet.Value(B, "hacking", Inventory.ToolBonus(s, playerId, "hacking"));
        Entropy.Record(s, "tech", 1, "hacked a terminal");
        if (skill < 5)
        {
            return;
        }
        t.Hacks++;
        var roll = Rolls.Check(player.Sheet, B, "hacking", skill, dice);
        if (!roll.Success)
        {
            if (roll.Fumble || s.Place(s.Game.PlaceId).Template.StartsWith("corp"))
            {
                var corp = s.Faction(s.Game.AttackerCorpId);
                s.Put(corp with { Heat = corp.Heat + 1 });
                foreach (var guard in s.Db.People.Where(p => p.PlaceId == s.Game.PlaceId && p.Role == "guard" && p.Alive).ToList())
                {
                    s.Put(guard with { Stance = "hostile" });
                }
            }
            return;
        }
        t.HacksDone++;
        if (Quests.Hacked(s, thing).Count > 0)
        {
            return;
        }
        if (!prop.Searched)
        {
            var take = 50 + roll.Margin * 40;
            s.Put(player with { Money = player.Money + take });
            s.Put(s.Db.Props.Single(p => p.Id == prop.Id) with { Searched = true });
            t.Earned += take;
        }
    }

    /// <summary>Sells junk and credsticks, haggles once, then buys healing and better armour and weapons for the build.</summary>
    static void Shop(Store s, Person keeper, Build build, Dice dice, Tally t)
    {
        var playerId = s.Game.PlayerId;
        var questItems = s.Db.Quests.Where(q => q.State is "active" or "offered" && q.TargetId is not null).Select(q => q.TargetId!.Value).ToHashSet();
        foreach (var item in Inventory.Held(s, playerId, "pack").Where(i => B.Items[i.DefId].Kind is "junk" or "money" or "data" && !questItems.Contains(i.Id) && i.DefId != "keycard").ToList())
        {
            var before = s.Person(playerId).Money;
            Inheritance.Shop.Sell(s, keeper, item);
            t.Earned += s.Person(playerId).Money - before;
        }
        if (Inventory.Held(s, keeper.Id, "stock").Count == 0)
        {
            return;
        }
        t.Haggles++;
        var text = Inheritance.Shop.Haggle(s, keeper, dice);
        t.HagglesWon += text.Contains("knocks") ? 1 : 0;
        var weaponSkill = build.Loadout.Select(id => B.Items[id].Weapon?.Skill).FirstOrDefault(k => k is not null) ?? "guns_pistol";
        var heals = Inventory.Held(s, playerId).Count(i => B.Items[i.DefId].Use?.Heal is not null);
        foreach (var item in Inventory.Held(s, keeper.Id, "stock").OrderByDescending(i => B.Items[i.DefId].Cost).ToList())
        {
            var def = B.Items[item.DefId];
            var price = Inheritance.Shop.Price(s, keeper, item, true);
            var money = s.Person(playerId).Money;
            var wanted = def.Use?.Heal is not null && heals < 3 && def.Id != "noodles"
                || def.Armor is { } armor && armor.Value > Inventory.Armor(s, playerId, armor.Slot) && money - price > 400
                || def.Weapon is { } w && w.Skill == weaponSkill && Damage.Parse(w.Damage).Average > CurrentDamage(s, playerId) && money - price > 400;
            if (Environment.GetEnvironmentVariable("PLAYTEST_DEBUG") is not null)
            {
                Console.WriteLine($"    shop {s.NameOf(keeper.Id)}: {def.Id} {price}¢ wanted={wanted} money={money} heals={heals}");
            }
            if (!wanted || price > money)
            {
                continue;
            }
            var msg = Inheritance.Shop.Buy(s, keeper, item);
            if (!msg.StartsWith("Bought"))
            {
                continue;
            }
            t.Spent += price;
            heals += def.Use?.Heal is not null ? 1 : 0;
            var slot = Inventory.EquipSlotFor(def);
            if (slot is not null && def.Use is null)
            {
                Inventory.Equip(s, playerId, s.Db.Items.Single(i => i.Id == item.Id), slot);
            }
            t.Log.Add($"{Hours(s)} bought {def.Name} for {price}¢");
        }
    }

    static double CurrentDamage(Store s, int playerId) =>
        Inventory.Weapon(s, playerId) is { } w ? Damage.Parse(w.Def.Weapon!.Damage).Average : 0;

    // ---------------- getting around ----------------

    /// <summary>Picks where to go: towards an active quest's target, else towards where a pending target will appear, else exploring.</summary>
    static void Move(Store s, Dice dice, Tally t)
    {
        var here = s.Game.PlaceId;
        var goals = new HashSet<int>();
        // pending targets appear in the next place of their template; the templates that lead there rank behind it
        var templates = new Dictionary<string, int>();
        foreach (var q in Quests.Active(s))
        {
            if (Goal(s, q) is { } place)
            {
                goals.Add(place);
            }
            var rank = 0;
            for (var p = q.Pending; p is { Length: > 0 }; p = QuestGen.ParentTemplate(p))
            {
                templates.TryAdd(p, rank++);
            }
        }
        // breadth-first over known exits
        var first = new Dictionary<int, Exit?> { [here] = null };
        var queue = new Queue<int>([here]);
        Exit? choice = null;
        var best = int.MaxValue;
        Exit? lead = null;
        while (queue.Count > 0 && choice is null)
        {
            var at = queue.Dequeue();
            foreach (var exit in s.Db.Exits.Where(e => e.FromId == at).OrderBy(e => e.Id))
            {
                var via = first[at] ?? exit;
                if (exit.ToId is null)
                {
                    // nearest of the best rank: breadth-first order means the first found at a rank is the nearest
                    if (templates.TryGetValue(exit.Template, out var rank) && rank < best)
                    {
                        best = rank;
                        lead = via;
                    }
                    continue;
                }
                if (first.ContainsKey(exit.ToId.Value))
                {
                    continue;
                }
                first[exit.ToId.Value] = via;
                if (goals.Contains(exit.ToId.Value))
                {
                    choice = via;
                    break;
                }
                queue.Enqueue(exit.ToId.Value);
            }
        }
        choice ??= lead;
        if (choice is null)
        {
            // explore: the nearest unexplored exit, else wander
            var reachable = first.Keys.ToHashSet();
            var open = s.Db.Exits.Where(e => e.ToId == null && reachable.Contains(e.FromId)).ToList();
            var pick = open.Count > 0 ? open[dice.Range(0, Math.Min(open.Count, 3))] : null;
            choice = pick is null ? null : first[pick.FromId] ?? pick;
            choice ??= s.Db.Exits.Where(e => e.FromId == here).ToList() is { Count: > 0 } any ? any[dice.Range(0, any.Count)] : null;
        }
        if (choice is null)
        {
            return;
        }
        Travel(s, choice, dice, t);
    }

    /// <summary>Where an active quest's target is now, if it exists somewhere yet.</summary>
    static int? Goal(Store s, Quest q)
    {
        if (q.TargetId is not { } id)
        {
            return null;
        }
        switch (q.Goal)
        {
            case "kill" or "talk":
                return s.Person(id).PlaceId;
            case "hack":
                return s.Db.Props.FirstOrDefault(p => p.ThingId == id)?.PlaceId;
            case "deliver":
                return q.GiverId is { } giver ? s.Person(giver).PlaceId : null;
            case "visit":
                return id;
            case "fetch":
                var item = s.Db.Items.SingleOrDefault(i => i.Id == id);
                if (item?.HolderId is not { } holder)
                {
                    return null;
                }
                if (holder == s.Game.PlayerId)
                {
                    return q.GiverId is { } g ? s.Person(g).PlaceId : null;
                }
                return s.Db.People.FirstOrDefault(p => p.Id == holder)?.PlaceId ?? s.Db.Props.FirstOrDefault(p => p.ThingId == holder)?.PlaceId;
            default:
                return null;
        }
    }

    /// <summary>The scene's Travel: locks (a keycard or Lockpicking, retried a few times), then the party goes through.</summary>
    static void Travel(Store s, Exit exit, Dice dice, Tally t)
    {
        var playerId = s.Game.PlayerId;
        if (exit.Locked)
        {
            var player = s.Person(playerId);
            var card = s.Db.Items.Any(i => i.HolderId == playerId && i.DefId == "keycard");
            var skill = player.Sheet.Value(B, "lockpicking", Inventory.ToolBonus(s, playerId, "lockpicking"));
            var open = card;
            for (var i = 0; i < 5 && !open; i++)
            {
                t.Locks++;
                open = Rolls.Check(player.Sheet, B, "lockpicking", skill, dice).Success;
                t.LocksOpened += open ? 1 : 0;
                Advance(s, 1);
            }
            if (!open)
            {
                // give up for now: the next pass picks again
                Advance(s, 5);
                return;
            }
            Entropy.Record(s, "stealth", 1, "opened a lock");
            s.Put(exit with { Locked = false });
        }
        var target = LocationGen.Enter(s, s.Db.Exits.Single(e => e.Id == exit.Id));
        var arrive = s.Db.Exits.Single(e => e.Id == exit.Id);
        foreach (var p in s.Db.People.Where(p => p.PlaceId == s.Game.PlaceId && p.Alive && (p.Role == "player" || (p.Role == "drone" && !Quests.Out(p)))).ToList())
        {
            s.Put(p with
            {
                PlaceId = target.Id,
                X = arrive.ToX + 0.5f,
                Y = arrive.ToY + 0.5f,
            });
        }
        s.Put(s.Game with { PlaceId = target.Id });
        Interest.Touch(s, target.Id);
        Advance(s, 3);
        Quests.Check(s);
    }
}
