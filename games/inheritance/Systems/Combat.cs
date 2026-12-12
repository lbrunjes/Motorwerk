using System.Numerics;

namespace Inheritance;

/// <summary>What someone is doing this second. Orders repeat each combat tick until changed or no longer possible.</summary>
public sealed record Order(string Kind, string Location = "torso")
{
    public static readonly Order Hold = new("hold");
    public static readonly Order Follow = new("follow");

    /// <summary>The orders offered in the pause menu, in display order.</summary>
    public static readonly string[] Kinds = ["attack", "all_out_attack", "aim", "all_out_defense", "take_cover", "follow", "hold", "use_item"];

    public static string Describe(string kind) => kind switch
    {
        "attack" => "Attack",
        "all_out_attack" => "All-out attack (+20% melee / +10% guns, no defense)",
        "aim" => "Aim (adds the weapon's aim bonus, +10% a second after)",
        "all_out_defense" => "Defend (+20% defenses, no attack)",
        "take_cover" => "Take cover (-20% to be shot)",
        "follow" => "Follow",
        "hold" => "Hold position",
        "use_item" => "Use medkit / stim",
        _ => kind,
    };
}

/// <summary>Combat state that changes every second: hit points and whether they're still up.</summary>
public sealed record Vitals(int HP, int MaxHP, bool Down = false, bool Dead = false, bool Stunned = false)
{
    public bool Active => !Down && !Dead && !Stunned;
}

/// <summary>The gear that matters in a fight. Armour is per slot ("body", "head").</summary>
public sealed record Kit(ItemDef? Weapon, int WeaponItem, int Shots, int BodyArmor, int HeadArmor, int Gear, int Reloading = 0)
{
    public bool Ranged => Weapon?.Weapon?.Ranged == true;
    public double Reach => Ranged ? Weapon!.Weapon!.Max : 1.5;

    public int ArmorFor(LocationDef location) => location.Armor == "head" ? HeadArmor : BodyArmor;
}

/// <summary>Everything an attack needs to know about one side.</summary>
public sealed record Fighter(string Name, Sheet Sheet, Vitals Vitals, Kit Kit, Order Order, int AimTicks, Vector2 Pos);

public sealed record AttackOutcome(Vitals Defender, Kit Attacker, IReadOnlyList<string> Log, int Injury, bool Hit, string Location);

/// <summary>
/// Percentile combat, one attack at a time, for the real-time-with-pause loop: each combat tick (one game second)
/// everyone carries out their order. Pure functions: the scene applies the outcomes.
/// </summary>
public static class Combat
{
    static readonly WeaponDef Fists = new("brawling", "1d3", "blunt");

    public static WeaponDef WeaponOf(Kit kit) => kit.Weapon?.Weapon ?? Fists;

    /// <summary>The attacker's chance to hit this defender, in percent, with every modifier applied.</summary>
    public static int ToHit(Fighter a, Fighter d, Book book)
    {
        var w = WeaponOf(a.Kit);
        var mods = book.Location(a.Order.Location).Penalty;
        if (w.Ranged)
        {
            mods += Damage.RangeMod(w, Vector2.Distance(a.Pos, d.Pos));
            mods += a.AimTicks > 0 ? w.Aim + 10 * Math.Min(2, a.AimTicks - 1) : 0;
            mods += a.Order.Kind == "all_out_attack" ? 10 : 0;
            mods += d.Order.Kind == "take_cover" ? -20 : 0;
        }
        else
        {
            mods += a.Order.Kind == "all_out_attack" ? 20 : 0;
        }
        return a.Sheet.Value(book, w.Skill, mods);
    }

    /// <summary>The defender's best defense in percent: Dodge, or a parry (half weapon skill) with a melee weapon against melee.</summary>
    public static (string Id, int Chance) Defense(Fighter d, bool vsRanged, Book book)
    {
        var best = ("dodge", d.Sheet.Value(book, "dodge"));
        var w = WeaponOf(d.Kit);
        if (!vsRanged && !w.Ranged)
        {
            var parry = d.Sheet.Value(book, w.Skill) / 2 + w.Parry;
            best = parry > best.Item2 ? (w.Skill, parry) : best;
        }
        var bonus = (d.Order.Kind == "all_out_defense" ? 20 : 0) + (d.Order.Kind == "take_cover" && vsRanged ? 10 : 0);
        return (best.Item1, best.Item2 + bonus);
    }

    public static bool InRange(Fighter a, Fighter d) => Vector2.Distance(a.Pos, d.Pos) <= a.Kit.Reach;

    /// <summary>
    /// One attack: the roll to hit (a hard success lands two hits of a burst, a critical three), the defense roll
    /// (it must match the attack's grade to stop it all; a lesser success stops one hit), then damage less armour.
    /// Returns the defender's new vitals, the attacker's kit (shots used) and a log.
    /// </summary>
    public static AttackOutcome Attack(Fighter a, Fighter d, Book book, Dice dice)
    {
        var log = new List<string>();
        var w = WeaponOf(a.Kit);
        var kit = a.Kit;
        var location = book.Location(a.Order.Location);
        if (w.Ranged)
        {
            if (kit.Shots <= 0)
            {
                return new(d.Vitals, kit with { Reloading = 2 }, [$"{a.Name} is out of ammo and reloads."], 0, false, location.Id);
            }
            kit = kit with { Shots = Math.Max(0, kit.Shots - w.Burst) };
        }
        var chance = ToHit(a, d, book);
        var roll = Rolls.Check(a.Sheet, book, w.Skill, chance, dice);
        var verb = w.Ranged ? "shoots at" : "strikes at";
        if (!roll.Success)
        {
            log.Add($"{a.Name} {verb} {d.Name} and misses ({roll.Roll:00} vs {chance}%).");
            return new(d.Vitals, kit, log, 0, false, location.Id);
        }
        var hits = w.Ranged ? Math.Min(w.Burst, roll.Grade - Grade.Failure) : 1;
        // an all-out attacker, or anyone down or stunned, can't defend
        if (d.Vitals.Active && d.Order.Kind != "all_out_attack")
        {
            var (id, defense) = Defense(d, w.Ranged, book);
            var dr = Rolls.Check(d.Sheet, book, id, defense, dice);
            if (dr.Grade >= roll.Grade)
            {
                log.Add($"{a.Name} {verb} {d.Name}, who {(id == "dodge" ? "dodges" : "parries")} ({dr.Roll:00} vs {defense}%).");
                return new(d.Vitals, kit, log, 0, false, location.Id);
            }
            hits = dr.Success ? Math.Max(1, hits - 1) : hits;
        }
        var damage = Damage.Parse(w.Damage);
        var type = book.DamageType(w.Type);
        var armor = d.Kit.ArmorFor(location) + d.Sheet.Value(book, "armor");
        var might = w.Ranged ? 0 : a.Sheet.Value(book, "might");
        var total = 0;
        for (var i = 0; i < hits; i++)
        {
            var raw = Math.Max(0, damage.Roll(dice) + might);
            total += Damage.Injury(raw, armor, type, location, roll.Critical && i == 0);
        }
        var vitals = Wound(d, total, w.Stun, book, dice, log);
        var where = location.Penalty == 0 ? "" : $" in the {location.Name.ToLowerInvariant()}";
        var how = roll.Critical ? " critically" : "";
        log.Insert(0, total > 0
            ? $"{a.Name}{how} hits {d.Name}{where}{(hits > 1 ? $" {hits} times" : "")} for {total}."
            : $"{a.Name} hits {d.Name}{where}, but the armour holds.");
        return new(vitals, kit, log, total, true, location.Id);
    }

    /// <summary>
    /// Applies injury. A stun weapon drops anyone who fails Grit (−5% a point of injury); a wound of half their HP or
    /// more staggers anyone who fails Grit; 0 HP is down, −HP is dead. Then any wound hooks from their traits.
    /// </summary>
    public static Vitals Wound(Fighter d, int injury, bool stun, Book book, Dice dice, List<string> log)
    {
        var before = d.Vitals;
        if (injury <= 0)
        {
            return before;
        }
        var v = before with { HP = before.HP - injury };
        var grit = d.Sheet.Value(book, "grit");
        if (stun && !Rolls.Check(d.Sheet, book, "grit", grit - injury * 5, dice).Success)
        {
            log.Add($"{d.Name} convulses and drops.");
            v = v with { Down = true };
        }
        if (injury * 2 >= v.MaxHP && !v.Down && !Rolls.Check(d.Sheet, book, "grit", grit, dice).Success)
        {
            log.Add($"{d.Name} reels from a major wound.");
            v = v with { Stunned = true };
        }
        if (v.HP <= -v.MaxHP)
        {
            log.Add($"{d.Name} is dead.");
            v = v with
            {
                Dead = true,
                Down = true,
            };
        }
        else if (v.HP <= 0 && !v.Down)
        {
            log.Add($"{d.Name} collapses.");
            v = v with { Down = true };
        }
        foreach (var t in d.Sheet.Traits)
        {
            if (book.Traits.GetValueOrDefault(t.Id)?.Hook is { } hook && Hooks.OnWound.TryGetValue(hook, out var rule))
            {
                v = rule(d.Sheet, book, before, v, dice, log, d.Name);
            }
        }
        return v;
    }

    /// <summary>The start of each second: a staggered fighter shakes it off with a Grit check.</summary>
    public static Vitals Recover(Fighter d, Book book, Dice dice)
    {
        var v = d.Vitals;
        if (v.Stunned && !v.Down && Rolls.Test(d.Sheet, book, "grit", 0, dice).Success)
        {
            v = v with { Stunned = false };
        }
        return v;
    }

    /// <summary>Turn order within a second: initiative, with a random fraction to break ties.</summary>
    public static double Initiative(Sheet s, Book book, Dice dice) => s.Value(book, "initiative") + dice.Unit();
}
