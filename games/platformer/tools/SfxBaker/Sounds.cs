namespace Platformer.SfxBaker;

/// <summary>Every sound the game plays, by the clip name Sfx.cs asks for. Each follows the matching function in the web version's sound.js.</summary>
public static class Sounds
{
    /// <summary>Each player slot has its own pitch, a step up a major scale.</summary>
    static readonly int[] Scale = [0, 2, 4, 5, 7, 9, 11, 12];

    static double Semi(double n) => Math.Pow(2, n / 12);

    static double SlotRatio(int slot) => Semi(Scale[slot % Scale.Length]);

    static readonly float[] Burst = Synth.Noise(1, 0.05, fade: true);
    static readonly float[] Rush = Synth.Noise(2, 0.5, fade: false);
    static readonly float[] Grit = Synth.Noise(3, 1, fade: false);

    public static IEnumerable<(string Name, Clip Clip)> All()
    {
        for (var slot = 0; slot < Scale.Length; slot++)
        {
            var r = SlotRatio(slot);
            var soft = Math.Sqrt(r);
            for (var v = 0; v < 3; v++)
            {
                yield return ($"jump-{slot}-{v}", Jump(v, r));
            }
            yield return ($"step-{slot}-pit", Step(soft, false));
            yield return ($"step-{slot}-pat", Step(soft, true));
            for (var level = 0; level < 3; level++)
            {
                yield return ($"land-{slot}-{level}", Land(soft, (level + 0.5) / 3));
            }
            yield return ($"checkpoint-{slot}", Checkpoint(soft));
            yield return ($"goal-{slot}", Goal(r));
            yield return ($"throw-{slot}", Throw(soft));
        }
        for (var level = 0; level < 3; level++)
        {
            yield return ($"crate-{level}", Crate((level + 0.5) / 3));
        }
        yield return ("lever-on", Lever(true));
        yield return ("lever-off", Lever(false));
        yield return ("level-complete", LevelComplete());
        yield return ("swing", Whoosh(new Clip(0), 0, 0.2, 0.2));
        for (var step = 0; step < 25; step++)
        {
            yield return ($"grow-{step}", Grow(step));
        }
        for (var v = 0; v < 6; v++)
        {
            yield return ($"rename-{v}", Rename(500 + v * 100));
        }
        yield return ("scree-up", Scree(1600));
        yield return ("scree-down", Scree(1300));
        yield return ("scrape", Scrape());
    }

    /// <summary>One "woo": a slide-whistle voice through a soft lowpass, with optional vibrato. The curve is (time, Hz) points.</summary>
    static void Woo(Clip c, double start, double dur, (double T, double Hz)[] curve, double ratio, double wobble = 0, double vol = 1)
    {
        var hz = new Curve(curve[0].Hz * ratio);
        foreach (var (t, f) in curve.Skip(1))
        {
            hz.Exp(t, f * ratio);
        }
        // Scaled down from the web version: the lowpass resonance makes the higher player pitches peak hard.
        var gain = new Curve(0.0001).Exp(0.03, vol * 0.72).Set(dur * 0.7, vol * 0.72).Exp(dur, 0.0001);
        var depth = new Curve(0).Lin(dur * 0.4, wobble * ratio);
        c.Tone(start, dur + 0.02, "triangle", hz, gain, new Biquad("lowpass", 4), _ => 1400,
            wobble > 0 ? t => depth.At(t) * Math.Sin(2 * Math.PI * 7 * t) : null);
    }

    /// <summary>The three jumps: "woo", "woo-woo" and the long wobbly "woooooo".</summary>
    static Clip Jump(int variant, double r)
    {
        var c = new Clip(0);
        LongWoo(c, variant, 0, r);
        return c;
    }

    static void LongWoo(Clip c, int variant, double t, double r)
    {
        if (variant == 0)
        {
            Woo(c, t, 0.22, [(0, 330), (0.18, 640)], r);
        }
        else if (variant == 1)
        {
            Woo(c, t, 0.13, [(0, 360), (0.11, 560)], r, vol: 0.8);
            Woo(c, t + 0.14, 0.16, [(0, 430), (0.13, 720)], r);
        }
        else
        {
            Woo(c, t, 0.65, [(0, 300), (0.2, 680), (0.55, 620), (0.65, 520)], r, wobble: 30);
        }
    }

    /// <summary>A simple note: quick attack, decay, optional pitch slide and lowpass.</summary>
    static void Note(Clip c, double start, double hz, double dur, string type = "triangle", double vol = 0.5, double to = 0, double lowpass = 0)
    {
        var pitch = new Curve(hz);
        if (to > 0)
        {
            pitch.Exp(dur * 0.8, to);
        }
        var gain = new Curve(0.0001).Exp(0.008, vol).Exp(dur, 0.0001);
        c.Tone(start, dur + 0.02, type, pitch, gain, lowpass > 0 ? new Biquad("lowpass", 1) : null, _ => lowpass);
    }

    /// <summary>A burst of filtered noise: clicks and knocks.</summary>
    static void Hiss(Clip c, double start, double dur, string type = "bandpass", double hz = 1000, double q = 1, double vol = 0.3) =>
        c.Noise(start, Burst, new Biquad(type, q), _ => hz, new Curve(vol).Exp(dur, 0.0001), Math.Min(dur + 0.01, 0.05));

    /// <summary>Air rushing past: noise through a bandpass sweeping up.</summary>
    static Clip Whoosh(Clip c, double start, double dur, double vol)
    {
        var sweep = new Curve(350).Exp(dur, 2400);
        // Twice the web level: filtered noise sounds quieter here next to the other clips.
        var gain = new Curve(0.0001).Exp(dur * 0.3, vol * 2).Exp(dur, 0.0001);
        c.Noise(start, Rush, new Biquad("bandpass", 1.2), sweep.At, gain, dur + 0.01);
        return c;
    }

    /// <summary>Footstep: a tiny pitched tick and a click of noise. "pit" is higher, "pat" lower.</summary>
    static Clip Step(double r, bool pat)
    {
        var c = new Clip(0);
        var hz = (pat ? 520 : 760) * r;
        c.Tone(0, 0.07, "triangle", new Curve(hz).Exp(0.05, hz * 0.55), new Curve(0.0001).Exp(0.004, 0.35).Exp(0.06, 0.0001));
        c.Noise(0, Burst, new Biquad("bandpass", 1.5), _ => (pat ? 1800 : 2600) * r, new Curve(0.12));
        return c;
    }

    /// <summary>Landing: a low thump dropping in pitch and a muffled bit of noise; harder is louder and deeper.</summary>
    static Clip Land(double r, double hardness)
    {
        var c = new Clip(0);
        var hz = (140 - hardness * 40) * r;
        var vol = 0.35 + hardness * 0.65;
        c.Tone(0, 0.22, "sine", new Curve(hz).Exp(0.16, hz * 0.35), new Curve(0.0001).Exp(0.006, vol).Exp(0.2, 0.0001));
        c.Noise(0, Burst, new Biquad("lowpass", 1), _ => 500, new Curve(0.25 * vol));
        return c;
    }

    /// <summary>New checkpoint: a bright rising ding-ding with a sparkle on top.</summary>
    static Clip Checkpoint(double r)
    {
        var c = new Clip(0);
        Note(c, 0, 988 * r, 0.18, vol: 0.4);
        Note(c, 0.09, 1319 * r, 0.35, vol: 0.45);
        Note(c, 0.09, 2637 * r, 0.3, "sine", 0.12);
        return c;
    }

    /// <summary>Lever: a mechanical clack, then a blip going up for on and down for off.</summary>
    static Clip Lever(bool on)
    {
        var c = new Clip(0);
        Hiss(c, 0, 0.03, "highpass", 2500, vol: 0.5);
        Note(c, 0, 160, 0.06, "square", 0.25, 90, 900);
        Note(c, 0.05, on ? 440 : 660, 0.14, "square", 0.18, on ? 880 : 330, 2000);
        return c;
    }

    /// <summary>A crate hitting the ground: a hollow wooden knock.</summary>
    static Clip Crate(double hard)
    {
        var c = new Clip(0);
        var vol = 0.3 + hard * 0.5;
        Note(c, 0, 230, 0.12, vol: vol, to: 120);
        Note(c, 0, 410, 0.07, "sine", vol * 0.5, 300);
        Hiss(c, 0, 0.05, hz: 900, q: 3, vol: vol * 0.6);
        return c;
    }

    /// <summary>One player reached the goal: a quick major arpeggio in their pitch.</summary>
    static Clip Goal(double r)
    {
        var c = new Clip(0);
        var notes = new[] { 0, 4, 7, 12 };
        var b = 523 * r / 1.5;
        for (var i = 0; i < notes.Length; i++)
        {
            Note(c, i * 0.07, b * Semi(notes[i]), i == 3 ? 0.4 : 0.12, "square", 0.18, lowpass: 2500);
        }
        return c;
    }

    /// <summary>Everyone made it: a short fanfare ending on a held chord, starting just after the last goal jingle.</summary>
    static Clip LevelComplete()
    {
        var c = new Clip(0);
        const double t = 0.4, C = 392;
        (int N, double D)[] run = [(0, 0.12), (4, 0.12), (7, 0.12), (12, 0.24)];
        for (var i = 0; i < run.Length; i++)
        {
            Note(c, t + i * 0.13, C * Semi(run[i].N), run[i].D + 0.05, "square", 0.2, lowpass: 3000);
        }
        foreach (var n in new[] { 12, 16, 19, 24 })
        {
            Note(c, t + 0.6, C * Semi(n), 1.1, vol: 0.22);
        }
        Note(c, t + 0.6, C, 1.1, "sine", 0.3);
        return c;
    }

    /// <summary>Throw: the thrower's "hup!" and a whoosh (the thrown player's "woooooo" is its own clip).</summary>
    static Clip Throw(double r)
    {
        var c = new Clip(0);
        Note(c, 0, 200 * r, 0.1, "square", 0.18, 140 * r, 900);
        return Whoosh(c, 0.02, 0.35, 0.35);
    }

    /// <summary>Growing: a soft blip, a semitone higher for each step.</summary>
    static Clip Grow(int step)
    {
        var c = new Clip(0);
        var hz = 262 * Semi(step);
        Note(c, 0, hz, 0.12, "square", 0.12, lowpass: 2500);
        Note(c, 0.04, hz * 1.5, 0.1, "sine", 0.08);
        return c;
    }

    static Clip Rename(double hz)
    {
        var c = new Clip(0);
        Note(c, 0, hz, 0.06, "square", 0.12, lowpass: 3000);
        Note(c, 0.06, hz * 1.33, 0.08, "square", 0.12, lowpass: 3000);
        return c;
    }

    /// <summary>
    /// Elevator screech: two detuned saws through a narrow bandpass with a fast wobble, metal on metal. Higher going up.
    /// The game restarts it every 0.3 s while an elevator moves, so it is a little longer than that and fades at both ends.
    /// </summary>
    static Clip Scree(double b)
    {
        var c = new Clip(0);
        var wobble = (Func<double, double>)(t => 70 * Math.Sin(2 * Math.PI * 12 * t));
        for (var k = 0; k < 2; k++)
        {
            c.Tone(0, 0.36, "sawtooth", new Curve(b + k * 23), new Curve(0.14), new Biquad("bandpass", 9), _ => b + 150, wobble);
        }
        return c.Fade(0.03, 0.05);
    }

    /// <summary>Crate scrape: low gritty noise with a rough wobble in volume. Restarted every 0.16 s while a crate is pushed.</summary>
    static Clip Scrape()
    {
        var c = new Clip(0);
        var bp = new Biquad("bandpass", 2.5);
        c.Add(0, 0.22, t =>
        {
            var x = Grit[(int)(t * Synth.Rate) % Grit.Length];
            var grit = 0.6 + 0.35 * Synth.Wave("square", 13 * t);
            return bp.Next(x, 380) * grit * 0.75;
        });
        return c.Fade(0.03, 0.05);
    }
}
