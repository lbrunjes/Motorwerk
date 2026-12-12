
namespace Inheritance;

/// <summary>A stat every character has (rules.json). Characters start at Start and buy steps up to Max.</summary>
public sealed record StatDef(string Id, string Name, string Desc, int Start = 40, int Min = 20, int Max = 80);

/// <summary>A value worked out from others: Base + the sum of value × factor, rounded down. Percent values are chances.</summary>
public sealed record DerivedDef(string Id, string Name, double Base = 0, Dictionary<string, double>? From = null, bool Percent = false);

/// <summary>How armour treats a kind of damage (armour value × Armor) and how much what gets through hurts (× Wound).</summary>
public sealed record DamageTypeDef(string Id, string Name, double Armor = 1, double Wound = 1);

/// <summary>Where an attack is aimed: a penalty to hit, a wound multiplier and the armour slot that covers it.</summary>
public sealed record LocationDef(string Id, string Name, int Penalty, double Wound, string Armor);

/// <summary>Character creation costs: points per stat step and per skill rank, and what a rank is worth.</summary>
public sealed record CreationDef(int StatStep = 5, int StatCost = 1, int RankCost = 1, int RankValue = 10, int MaxRank = 5);

public sealed record SkillDef(string Id, string Name, string Stat, bool Trained = false);

/// <summary>A perk (positive cost) or flaw (negative). Cost and Mods are per level; Hook names a rule in <see cref="Hooks"/>.</summary>
public sealed record TraitDef(string Id, string Name, int Cost, int Max, string Desc, string? Sink = null, bool Required = false,
    Dictionary<string, int>? Mods = null, string? Hook = null)
{
    public bool IsPerk => Cost > 0;
}

public sealed record WeaponDef(string Skill, string Damage, string Type = "ballistic", int Range = 0, int Max = 0, int Aim = 0,
    int Burst = 1, int Shots = 0, int Parry = 0, bool Stun = false)
{
    public bool Ranged => Max > 0;
}

public sealed record ArmorDef(int Value, string Slot);

public sealed record UseDef(string? Heal = null, string? Skill = null);

public sealed record ItemDef(string Id, string Name, string Kind, int W, int H, double Weight, int Cost, string Icon, string Color,
    string[] Tags, WeaponDef? Weapon = null, ArmorDef? Armor = null, UseDef? Use = null, Dictionary<string, int>? Mods = null);

/// <summary>The data files' shapes: assets/data/rules.json, skills.json and friends.</summary>
public sealed record RulesFile(StatDef[] Stats, DerivedDef[] Derived, DamageTypeDef[] DamageTypes, LocationDef[] Locations, CreationDef Creation);

public sealed record SkillFile(SkillDef[] Skills);

public sealed record TraitFile(TraitDef[] Traits);

public sealed record ItemFile(ItemDef[] Items);

public sealed record TextFile(Dictionary<string, string[]> Rules);

/// <summary>
/// The static rules data (stats, derived values, damage types, hit locations, skills, traits, items, text), read from
/// assets/data/*.json. Loaded once by the game (from engine.Assets) or by tests and the Baker (from disk, see their Files)
/// and then shared read-only through <see cref="Current"/>.
/// </summary>
public sealed class Book
{
    public required IReadOnlyList<StatDef> Stats { get; init; }
    public required IReadOnlyDictionary<string, DerivedDef> Derived { get; init; }
    public required IReadOnlyDictionary<string, DamageTypeDef> DamageTypes { get; init; }
    public required IReadOnlyList<LocationDef> Locations { get; init; }
    public required CreationDef Creation { get; init; }
    public required IReadOnlyDictionary<string, SkillDef> Skills { get; init; }
    public required IReadOnlyDictionary<string, TraitDef> Traits { get; init; }
    /// <summary>In file order: an item's index here is its frame in items.png.</summary>
    public required IReadOnlyList<ItemDef> ItemList { get; init; }
    public required IReadOnlyDictionary<string, ItemDef> Items { get; init; }
    public required Grammar Text { get; init; }

    static Book? current;

    public static Book Current
    {
        get => current ?? throw new InvalidOperationException("Book.Current used before the rules were loaded.");
        set => current = value;
    }

    /// <summary>Builds the book from the data files (the game reads them with engine.Assets.Json).</summary>
    public static Book From(RulesFile? rules, SkillFile? skills, TraitFile? traits, ItemFile? items, TextFile? text)
    {
        if (rules is null || skills is null || traits is null || items is null || text is null)
        {
            throw new InvalidOperationException("A rules file in assets/data is missing or unreadable.");
        }
        return new Book
        {
            Stats = rules.Stats,
            Derived = rules.Derived.ToDictionary(d => d.Id),
            DamageTypes = rules.DamageTypes.ToDictionary(d => d.Id),
            Locations = rules.Locations,
            Creation = rules.Creation,
            Skills = skills.Skills.ToDictionary(s => s.Id),
            Traits = traits.Traits.ToDictionary(t => t.Id),
            ItemList = items.Items,
            Items = items.Items.ToDictionary(i => i.Id),
            Text = new Grammar(text.Rules),
        };
    }

    public StatDef? Stat(string id) => Stats.FirstOrDefault(s => s.Id == id);

    public LocationDef Location(string id) => Locations.FirstOrDefault(l => l.Id == id) ?? Locations[0];

    public DamageTypeDef DamageType(string id) => DamageTypes.GetValueOrDefault(id) ?? new DamageTypeDef(id, id);

    /// <summary>The display name of anything a modifier can name: a stat, a derived value or a skill.</summary>
    public string NameOf(string id) =>
        Stat(id)?.Name ?? Derived.GetValueOrDefault(id)?.Name ?? Skills.GetValueOrDefault(id)?.Name ?? id;

    public int ItemFrame(string id) => ItemList.Select((d, i) => (d, i)).First(x => x.d.Id == id).i;

    public IEnumerable<ItemDef> Tagged(string tag) => ItemList.Where(i => i.Tags.Contains(tag));
}
