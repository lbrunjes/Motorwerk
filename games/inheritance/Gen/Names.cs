namespace Inheritance;

/// <summary>Names from the text grammar, all deterministic from the Rng they're given.</summary>
public static class Names
{
    public static string Person(Rng rng) =>
        rng.Chance(0.15) ? Book.Current.Text.Expand("#first# '#handle#' #last#", rng) : Book.Current.Text.Expand("#first# #last#", rng);

    public static string Corp(Rng rng) => Book.Current.Text.Expand("#corp_head# #corp_tail#", rng);

    public static string Gang(Rng rng) => Book.Current.Text.Expand("#gang_name.cap#", rng);

    public static string Shop(Rng rng) => Book.Current.Text.Expand("#shop_name#", rng);

    public static string Initials(Rng rng) => $"{(char)('A' + rng.Range(0, 26))}.{(char)('A' + rng.Range(0, 26))}.";
}
