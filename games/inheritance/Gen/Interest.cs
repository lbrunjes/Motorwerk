namespace Inheritance;

/// <summary>
/// The player's attention is what grows the world. Talking to someone, inspecting an item, searching a prop,
/// asking about a place all add interest; crossing a threshold generates the next level of detail.
/// </summary>
public static class Interest
{
    /// <summary>Interest needed for each person detail level (index = level).</summary>
    static readonly int[] PersonThresholds = [0, 0, 2, 5, 9];

    /// <summary>Adds interest to a thing and deepens it if a threshold is crossed. Returns true if it deepened.</summary>
    public static bool Touch(Store s, int thingId, int amount = 1)
    {
        var thing = s.Thing(thingId);
        var interest = thing.Interest + amount;
        s.Put(thing with
        {
            Interest = interest,
            Known = true,
        });
        if (thing.Kind != "person")
        {
            return false;
        }
        var next = thing.Detail + 1;
        if (next < PersonThresholds.Length && interest >= PersonThresholds[next])
        {
            PersonGen.Deepen(s, thingId);
            return true;
        }
        return false;
    }

    /// <summary>Inspecting an item or prop: the first time gives its story, later looks may add more.</summary>
    public static List<Fact> Inspect(Store s, int thingId)
    {
        var thing = s.Thing(thingId);
        Touch(s, thingId);
        var known = LoreGen.Known(s, thingId);
        if (known.Count == 0 || (thing.Interest >= 3 * known.Count && known.Count < 4))
        {
            return LoreGen.Reveal(s, thingId, new Rng(Entropy.SeedFor(s, "inspect", thingId, known.Count)));
        }
        return [];
    }

    /// <summary>The Thing behind a prop, created on first interest.</summary>
    public static int ThingFor(Store s, Prop prop)
    {
        if (prop.ThingId is { } id)
        {
            return id;
        }
        var name = prop.Kind switch
        {
            "wreck" => "Burning Air Car",
            "terminal" => "Terminal",
            "sign" => "Neon Sign",
            "safe" => "Wall Safe",
            _ => char.ToUpperInvariant(prop.Kind[0]) + prop.Kind[1..],
        };
        var thing = s.NewThing("prop", name, Seed.Of(prop.PlaceId, prop.X, prop.Y, prop.Kind), detail: 0, known: true);
        s.Put(prop with { ThingId = thing.Id });
        return thing.Id;
    }
}
