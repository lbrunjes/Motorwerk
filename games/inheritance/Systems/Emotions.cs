namespace Inheritance;

/// <summary>
/// Relationships as a stack of emotions. Each event pushes an entry (one of Plutchik's eight feelings, an
/// intensity, the event that caused it). Entries fade: weight = intensity × 0.5^(age / half-life). How someone
/// feels about a target is the faded sum per feeling; their attitude, a GURPS reaction modifier, is derived from that.
/// </summary>
public static class Emotions
{
    /// <summary>How long each feeling takes to halve, in game hours. Anger and fear fade fast; trust and disgust linger.</summary>
    public static float HalfLife(Feeling kind) => kind switch
    {
        Feeling.Surprise => 1,
        Feeling.Anger => 12,
        Feeling.Fear => 18,
        Feeling.Joy => 24,
        Feeling.Anticipation => 24,
        Feeling.Sadness => 72,
        Feeling.Trust => 240,
        _ => 240,
    };

    public static Emotion Push(Store s, int holder, int target, Feeling kind, float intensity, int? cause = null) =>
        s.Add(new Emotion
        {
            HolderId = holder,
            TargetId = target,
            Kind = kind,
            Intensity = intensity,
            HalfLife = HalfLife(kind),
            CauseId = cause,
            At = s.Clock,
        });

    /// <summary>The faded strength of each feeling the holder has towards the target at a given game time (minutes).</summary>
    public static Dictionary<Feeling, float> Current(IEnumerable<Emotion> stack, double now)
    {
        var totals = Enum.GetValues<Feeling>().ToDictionary(f => f, _ => 0f);
        foreach (var e in stack)
        {
            var ageHours = Math.Max(0, now - e.At) / 60.0;
            totals[e.Kind] += e.Intensity * (float)Math.Pow(0.5, ageHours / Math.Max(0.01, e.HalfLife));
        }
        return totals;
    }

    public static List<Emotion> Stack(Store s, int holder, int target) =>
        [.. s.Db.Emotions.Where(e => e.HolderId == holder && e.TargetId == target)];

    public static Dictionary<Feeling, float> Current(Store s, int holder, int target) => Current(Stack(s, holder, target), s.Clock);

    /// <summary>A reaction modifier from −10 to +10: warm feelings minus hostile ones.</summary>
    public static int Attitude(IReadOnlyDictionary<Feeling, float> f)
    {
        var warm = f[Feeling.Joy] + f[Feeling.Trust] + f[Feeling.Anticipation] * 0.5f;
        var cold = f[Feeling.Anger] + f[Feeling.Disgust] + f[Feeling.Fear] * 0.5f + f[Feeling.Sadness] * 0.25f;
        return Math.Clamp((int)MathF.Round(warm - cold), -10, 10);
    }

    public static int Attitude(Store s, int holder, int target) => Attitude(Current(s, holder, target));

    /// <summary>The strongest feeling right now, for describing someone's mood ("wary", "angry"...).</summary>
    public static (Feeling Kind, float Strength) Dominant(IReadOnlyDictionary<Feeling, float> f) =>
        f.OrderByDescending(kv => kv.Value).Select(kv => (kv.Key, kv.Value)).First();

    public static string Describe(IReadOnlyDictionary<Feeling, float> f)
    {
        var (kind, strength) = Dominant(f);
        if (strength < 0.75f)
        {
            return "indifferent";
        }
        var strong = strength > 4;
        return kind switch
        {
            Feeling.Joy => strong ? "delighted" : "pleased",
            Feeling.Trust => strong ? "devoted" : "trusting",
            Feeling.Fear => strong ? "terrified" : "afraid",
            Feeling.Surprise => strong ? "astonished" : "surprised",
            Feeling.Sadness => strong ? "grieving" : "sad",
            Feeling.Disgust => strong ? "loathing" : "disgusted",
            Feeling.Anger => strong ? "furious" : "angry",
            _ => strong ? "eager" : "curious",
        };
    }

    /// <summary>
    /// Gossip: people close to the holder pick up a weaker copy of a strong feeling about the target.
    /// "Close" means they share a faction or place.
    /// </summary>
    public static void Spread(Store s, int holder, int target, Feeling kind, float intensity, int? cause)
    {
        if (intensity < 2)
        {
            return;
        }
        var person = s.Db.People.SingleOrDefault(p => p.Id == holder);
        if (person is null)
        {
            return;
        }
        var circle = s.Db.People
            .Where(p => p.Id != holder && p.Id != target && p.Alive && p.Role != "drone" && p.Role != "player"
                && ((person.FactionId != null && p.FactionId == person.FactionId) || (person.PlaceId != null && p.PlaceId == person.PlaceId)))
            .Select(p => p.Id)
            .Take(6)
            .ToList();
        foreach (var id in circle)
        {
            Push(s, id, target, kind, intensity * 0.4f, cause);
        }
    }
}
