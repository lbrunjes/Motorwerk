using System.Text.RegularExpressions;

namespace Inheritance;

/// <summary>Dice notation: Count dice of Sides, plus Add, e.g. 2d6+1. Count 0 is a flat amount ("3").</summary>
public readonly record struct DiceRoll(int Count, int Sides, int Add)
{
    public int Roll(Dice dice)
    {
        var total = Add;
        for (var i = 0; i < Count; i++)
        {
            total += dice.Range(1, Sides + 1);
        }
        return Math.Max(0, total);
    }

    public int Most => Count * Sides + Add;
    public double Average => Count * (Sides + 1) / 2.0 + Add;
    public override string ToString() => Count == 0 ? $"{Add}" : $"{Count}d{Sides}{(Add == 0 ? "" : Add.ToString("+0;-0"))}";
}

public static class Damage
{
    // A plain Regex: the engine compiles games without source generators, so [GeneratedRegex] isn't available.
    static readonly Regex DicePattern = new(@"^\s*(?:(?<count>\d+)d(?<sides>\d+))?\s*(?<add>[+-]?\s*\d+)?\s*$", RegexOptions.Compiled);

    /// <summary>Parses "2d6+1", "1d6", "1d3-1" or a flat "3". Anything unreadable is 1d6.</summary>
    public static DiceRoll Parse(string text)
    {
        var m = DicePattern.Match(text);
        if (!m.Success || (!m.Groups["count"].Success && !m.Groups["add"].Success))
        {
            return new(1, 6, 0);
        }
        var add = m.Groups["add"].Success ? int.Parse(m.Groups["add"].Value.Replace(" ", "")) : 0;
        return m.Groups["count"].Success
            ? new(int.Parse(m.Groups["count"].Value), int.Parse(m.Groups["sides"].Value), add)
            : new(0, 0, add);
    }

    /// <summary>
    /// Injury from one hit: the damage roll less armour (scaled by the damage type), then times the type's and the
    /// location's wound multipliers. At least 1 if anything got through. A critical ignores armour.
    /// </summary>
    public static int Injury(int damage, int armor, DamageTypeDef type, LocationDef location, bool critical = false)
    {
        var through = damage - (critical ? 0 : (int)Math.Round(armor * type.Armor));
        if (through <= 0)
        {
            return 0;
        }
        return Math.Max(1, (int)Math.Floor(through * type.Wound * location.Wound));
    }

    /// <summary>The range modifier for a gun: +10 point blank, none out to its range, then -10 per range band beyond.</summary>
    public static int RangeMod(WeaponDef weapon, double distance)
    {
        if (distance <= 2)
        {
            return 10;
        }
        if (distance <= weapon.Range || weapon.Range <= 0)
        {
            return 0;
        }
        return -10 * (int)Math.Ceiling((distance - weapon.Range) / weapon.Range);
    }
}
