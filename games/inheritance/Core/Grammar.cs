using System.Text;

namespace Inheritance;

/// <summary>
/// A small Tracery-style text expander. "#rule#" picks one option of the rule (deterministically, from the Rng);
/// "#rule.cap#" capitalises it; "#rule.a#" adds "a"/"an". Variables passed in win over rules of the same name.
/// </summary>
public sealed class Grammar(IReadOnlyDictionary<string, string[]> rules)
{
    public IReadOnlyDictionary<string, string[]> Rules => rules;

    public string Expand(string text, Rng rng, IReadOnlyDictionary<string, string>? vars = null, int depth = 0)
    {
        if (depth > 12 || !text.Contains('#'))
        {
            return text;
        }
        var output = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            var start = text.IndexOf('#', i);
            var end = start < 0 ? -1 : text.IndexOf('#', start + 1);
            if (start < 0 || end < 0)
            {
                output.Append(text, i, text.Length - i);
                break;
            }
            output.Append(text, i, start - i);
            output.Append(Symbol(text[(start + 1)..end], rng, vars, depth));
            i = end + 1;
        }
        return output.ToString();
    }

    string Symbol(string symbol, Rng rng, IReadOnlyDictionary<string, string>? vars, int depth)
    {
        var parts = symbol.Split('.');
        var key = parts[0];
        string value;
        if (vars is not null && vars.TryGetValue(key, out var v))
        {
            value = v;
        }
        else if (rules.TryGetValue(key, out var options) && options.Length > 0)
        {
            value = Expand(rng.Pick(options), rng, vars, depth + 1);
        }
        else
        {
            value = key;
        }
        foreach (var modifier in parts.Skip(1))
        {
            value = modifier switch
            {
                "cap" when value.Length > 0 => char.ToUpperInvariant(value[0]) + value[1..],
                "a" => ("aeiou".Contains(char.ToLowerInvariant(value.FirstOrDefault())) ? "an " : "a ") + value,
                "upper" => value.ToUpperInvariant(),
                _ => value,
            };
        }
        return value;
    }
}
