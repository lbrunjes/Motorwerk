namespace Inheritance;

/// <summary>How well a check went, worst to best. Contests compare grades.</summary>
public enum Grade
{
    Fumble,
    Failure,
    Success,
    Hard,
    Critical,
}

public readonly record struct RollResult(int Roll, int Chance, Grade Grade)
{
    public bool Success => Grade >= Grade.Success;
    public bool Critical => Grade == Grade.Critical;
    public bool Fumble => Grade == Grade.Fumble;
    public int Margin => Chance - Roll;
}

/// <summary>Percentile checks and contests. All real randomness comes from the Dice passed in.</summary>
public static class Rolls
{
    public static int D100(Dice dice) => dice.Range(1, 101);

    /// <summary>
    /// Grades a d100 roll against a chance. 01-05 always succeed and 96-00 always fail; a tenth of the chance or under
    /// (always 01) is critical, half is hard. 00 is always a fumble, and so is any 96+ when the chance was under 50.
    /// </summary>
    public static RollResult Judge(int roll, int chance)
    {
        var grade = roll switch
        {
            >= 96 when roll == 100 || chance < 50 => Grade.Fumble,
            >= 96 => Grade.Failure,
            _ when roll <= Math.Max(1, chance / 10) => Grade.Critical,
            _ when roll <= chance / 2 => Grade.Hard,
            _ when roll <= Math.Max(5, chance) => Grade.Success,
            _ => Grade.Failure,
        };
        return new(roll, chance, grade);
    }

    /// <summary>A bare check against a chance, with no one's traits involved.</summary>
    public static RollResult Check(int chance, Dice dice) => Judge(D100(dice), chance);

    /// <summary>Someone checks against a chance they worked out for <paramref name="id"/>; their traits' hooks may change the result.</summary>
    public static RollResult Check(Sheet s, Book book, string id, int chance, Dice dice)
    {
        var roll = Check(chance, dice);
        foreach (var t in s.Traits)
        {
            if (book.Traits.GetValueOrDefault(t.Id)?.Hook is { } hook && Hooks.OnRoll.TryGetValue(hook, out var rule))
            {
                roll = rule(s, id, roll, dice);
            }
        }
        return roll;
    }

    /// <summary>Someone checks a value (a skill, stat or percent value) by id, plus modifiers.</summary>
    public static RollResult Test(Sheet s, Book book, string id, int mods, Dice dice) =>
        Check(s, book, id, s.Value(book, id) + mods, dice);

    /// <summary>
    /// A contest: both roll and the better grade wins; between equal successes the higher roll wins.
    /// Returns how many grades A won by (negative if B won, 0 if both failed alike).
    /// </summary>
    public static int Contest(int a, int b, Dice dice)
    {
        var ra = Check(a, dice);
        var rb = Check(b, dice);
        var by = (int)ra.Grade - (int)rb.Grade;
        if (by == 0 && ra.Success)
        {
            return ra.Roll >= rb.Roll ? 1 : -1;
        }
        return by;
    }
}
