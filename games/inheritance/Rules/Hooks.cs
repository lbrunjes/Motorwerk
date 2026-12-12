namespace Inheritance;

/// <summary>
/// Special rules too odd for modifiers, registered by id. A trait in traits.json names one with "hook"; the rules call
/// it at the matching moment. To add a rule: write it here under a new id and give a trait that id.
/// </summary>
public static class Hooks
{
    /// <summary>After someone's check: may change the result (a reroll, a downgrade).</summary>
    public delegate RollResult RollHook(Sheet sheet, string id, RollResult roll, Dice dice);

    /// <summary>After someone is wounded: may change their new vitals. Adds to the log when it does.</summary>
    public delegate Vitals WoundHook(Sheet sheet, Book book, Vitals before, Vitals after, Dice dice, List<string> log, string name);

    public static readonly Dictionary<string, RollHook> OnRoll = new()
    {
        ["reroll_fumbles"] = (_, _, roll, dice) => roll.Fumble ? Rolls.Check(roll.Chance, dice) : roll,
    };

    public static readonly Dictionary<string, WoundHook> OnWound = new()
    {
        ["last_stand"] = (sheet, book, before, after, dice, log, name) =>
        {
            if (!after.Down || after.Dead || before.HP <= 1 || !Rolls.Check(sheet.Value(book, "grit"), dice).Success)
            {
                return after;
            }
            log.Add($"{name} refuses to go down.");
            return after with
            {
                HP = 1,
                Down = false,
            };
        },
    };
}
