namespace Inheritance;

/// <summary>
/// Which sprite-sheet layers draw a person: skin, legs, torso style and colour, hair, cyberware.
/// Stored as a short string on the Person row. Generated looks come from the person's seed, so the same
/// person always looks the same (deterministic layering).
/// </summary>
public sealed record Look(int Skin, int Legs, int Torso, int TorsoColor, int HairStyle, int HairColor, int Cyber)
{
    public static readonly Look Default = new(1, 0, 0, 0, 1, 0, -1);

    public string Encode() => string.Join('.', Skin, Legs, Torso, TorsoColor, HairStyle, HairColor, Cyber);

    public static Look Decode(string text)
    {
        var parts = text.Split('.');
        if (parts.Length != 7 || !parts.All(p => int.TryParse(p, out _)))
        {
            return Default;
        }
        var n = parts.Select(int.Parse).ToArray();
        return new(n[0], n[1], n[2], n[3], n[4], n[5], n[6]);
    }

    /// <summary>A look for an occupation: guards wear armour, corporate people suits, the street hoodies and jackets.</summary>
    public static Look Generate(Rng rng, string occupation)
    {
        var torso = occupation switch
        {
            "security guard" or "cop" or "enforcer" => 3,
            "executive" or "journalist" or "fixer" => 0,
            "netrunner" or "courier" or "dealer" => 2,
            _ => rng.Range(0, Sheets.TorsoStyles),
        };
        var color = occupation switch
        {
            "security guard" or "enforcer" => 7,
            "cop" => 3,
            "street doc" => 1,
            _ => rng.Range(0, Sheets.ClothColors),
        };
        var cyber = rng.Chance(occupation is "netrunner" or "enforcer" or "street doc" ? 0.7 : 0.25) ? rng.Range(0, Sheets.CyberStyles) : -1;
        return new(rng.Range(0, Sheets.SkinTones - 1), rng.Range(0, Sheets.ClothColors), torso, color,
            rng.Range(0, Sheets.HairStyles), rng.Range(0, Sheets.HairColors), cyber);
    }

    /// <summary>The (sheet, frame) layers to draw, bottom first.</summary>
    public IEnumerable<(string Sheet, int Frame)> Layers(int direction, int pose, int gear)
    {
        yield return (Sheets.Body, Sheets.Frame(Skin, direction, pose));
        yield return (Sheets.Legs, Sheets.Frame(Legs, direction, pose));
        yield return (Sheets.Torso, Sheets.Frame(Torso * Sheets.ClothColors + TorsoColor, direction, pose));
        yield return (Sheets.Hair, Sheets.Frame(HairStyle * Sheets.HairColors + HairColor, direction, pose));
        if (Cyber >= 0)
        {
            yield return (Sheets.Cyber, Sheets.Frame(Cyber, direction, pose));
        }
        if (gear >= 0 && pose != Sheets.PoseDown)
        {
            yield return (Sheets.Gear, Sheets.Frame(gear, direction, pose));
        }
    }

    /// <summary>Which held-gear layer a weapon shows as: pistol, smg, rifle, blade or baton (−1 for none).</summary>
    public static int GearFor(ItemDef? weapon) => weapon?.Icon switch
    {
        "pistol" or "pistol_small" => 0,
        "smg" => 1,
        "rifle" or "shotgun" => 2,
        "knife" or "blade" or "katana" => 3,
        "baton" => 4,
        _ => -1,
    };
}
