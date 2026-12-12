namespace Platformer.SfxBaker;

/// <summary>A value that changes over time, like a Web Audio AudioParam: set points and ramps between them.</summary>
public sealed class Curve(double start)
{
    readonly List<(double T, double V, char Kind)> points = [(0, start, 's')];

    public Curve Set(double t, double v)
    {
        points.Add((t, v, 's'));
        return this;
    }

    /// <summary>Exponential ramp ending at time t (values must be above zero, as in Web Audio).</summary>
    public Curve Exp(double t, double v)
    {
        points.Add((t, v, 'e'));
        return this;
    }

    public Curve Lin(double t, double v)
    {
        points.Add((t, v, 'l'));
        return this;
    }

    public double At(double t)
    {
        var (pt, pv) = (points[0].T, points[0].V);
        foreach (var (et, ev, kind) in points.Skip(1))
        {
            if (t < et)
            {
                if (kind == 's')
                {
                    return pv;
                }
                var k = (t - pt) / (et - pt);
                if (k < 0)
                {
                    return pv;
                }
                return kind == 'l' ? pv + (ev - pv) * k : pv * Math.Pow(ev / pv, k);
            }
            (pt, pv) = (et, ev);
        }
        return pv;
    }
}

/// <summary>An RBJ biquad filter with the coefficients Web Audio uses; the frequency may change per sample.</summary>
public sealed class Biquad(string type, double q)
{
    double x1, x2, y1, y2, b0, b1, b2, a1, a2, lastHz = -1;

    public double Next(double x, double hz)
    {
        if (hz != lastHz)
        {
            Coefficients(hz);
        }
        var y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
        (x2, x1, y2, y1) = (x1, x, y1, y);
        return y;
    }

    void Coefficients(double hz)
    {
        lastHz = hz;
        var w = 2 * Math.PI * Math.Clamp(hz, 10, Synth.Rate / 2 - 10) / Synth.Rate;
        var (cos, sin) = (Math.Cos(w), Math.Sin(w));
        // Web Audio's lowpass and highpass take Q in dB; bandpass takes it as is.
        var alpha = type == "bandpass" ? sin / (2 * q) : sin / (2 * Math.Pow(10, q / 20));
        var a0 = 1 + alpha;
        (b0, b1, b2) = type switch
        {
            "lowpass" => ((1 - cos) / 2, 1 - cos, (1 - cos) / 2),
            "highpass" => ((1 + cos) / 2, -(1 + cos), (1 + cos) / 2),
            _ => (alpha, 0.0, -alpha),
        };
        (b0, b1, b2, a1, a2) = (b0 / a0, b1 / a0, b2 / a0, -2 * cos / a0, (1 - alpha) / a0);
    }
}

public static class Synth
{
    public const int Rate = 44100;

    /// <summary>The overall level: the web version's master gain was 0.3; this keeps loud chords from clipping.</summary>
    public const double Master = 0.75;

    public static double Wave(string type, double phase)
    {
        var p = phase - Math.Floor(phase);
        return type switch
        {
            "sine" => Math.Sin(2 * Math.PI * p),
            "square" => p < 0.5 ? 1 : -1,
            "sawtooth" => 2 * p - 1,
            _ => 1 - 4 * Math.Abs(p - 0.5),
        };
    }

    /// <summary>Noise that is the same on every run, fading out over its length as the web version's was.</summary>
    public static float[] Noise(int seed, double seconds, bool fade)
    {
        var random = new Random(seed);
        var data = new float[(int)(Rate * seconds)];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (float)((random.NextDouble() * 2 - 1) * (fade ? 1 - (double)i / data.Length : 1));
        }
        return data;
    }

    public static string FindGame()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "platformer.csproj")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("Can't find the platformer folder; pass the output folder.");
    }
}

/// <summary>A clip being built: voices are mixed into it at their start times.</summary>
public sealed class Clip(double seconds)
{
    public float[] Samples { get; private set; } = new float[(int)(seconds * Synth.Rate)];

    public void Add(double start, double length, Func<double, double> voice)
    {
        var from = (int)(start * Synth.Rate);
        var to = (int)((start + length) * Synth.Rate);
        if (to > Samples.Length)
        {
            var grown = Samples;
            Array.Resize(ref grown, to);
            Samples = grown;
        }
        for (var i = from; i < to; i++)
        {
            Samples[i] += (float)(voice((i - from) / (double)Synth.Rate) * Synth.Master);
        }
    }

    /// <summary>An oscillator with a pitch curve, through an optional filter, into a volume curve. Times are from the voice's start.</summary>
    public void Tone(double start, double length, string type, Curve hz, Curve gain, Biquad? filter = null, Func<double, double>? filterHz = null,
        Func<double, double>? vibrato = null)
    {
        var phase = 0.0;
        Add(start, length, t =>
        {
            phase += (hz.At(t) + (vibrato?.Invoke(t) ?? 0)) / Synth.Rate;
            var x = Synth.Wave(type, phase);
            if (filter != null)
            {
                x = filter.Next(x, filterHz?.Invoke(t) ?? 1000);
            }
            return x * gain.At(t);
        });
    }

    /// <summary>A noise buffer played through a filter into a volume curve, at a playback rate.</summary>
    public void Noise(double start, float[] noise, Biquad filter, Func<double, double> filterHz, Curve gain, double length = -1, double rate = 1,
        bool loop = false)
    {
        var len = length >= 0 ? length : noise.Length / (double)Synth.Rate / rate;
        Add(start, len, t =>
        {
            var i = (int)(t * Synth.Rate * rate);
            if (loop)
            {
                i %= noise.Length;
            }
            var x = i < noise.Length ? noise[i] : 0;
            return filter.Next(x, filterHz(t)) * gain.At(t);
        });
    }

    /// <summary>Short fades at both ends, for the clips that are retriggered to sound like a loop.</summary>
    public Clip Fade(double inSeconds, double outSeconds)
    {
        var (fin, fout) = ((int)(inSeconds * Synth.Rate), (int)(outSeconds * Synth.Rate));
        for (var i = 0; i < Samples.Length; i++)
        {
            var k = Math.Min(1, Math.Min(fin == 0 ? 1 : i / (double)fin, fout == 0 ? 1 : (Samples.Length - 1 - i) / (double)fout));
            Samples[i] *= (float)k;
        }
        return this;
    }
}

public static class Wav
{
    public static void Write(string path, Clip clip)
    {
        var samples = clip.Samples;
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8);
        w.Write(36 + samples.Length * 2);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(Synth.Rate);
        w.Write(Synth.Rate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(samples.Length * 2);
        foreach (var s in samples)
        {
            w.Write((short)Math.Round(Math.Clamp(s, -1f, 1f) * short.MaxValue));
        }
    }
}
