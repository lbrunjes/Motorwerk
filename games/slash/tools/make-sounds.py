#!/usr/bin/env python3
"""Makes //SLASH//'s sound effects: small retro synth sounds, written as 16-bit mono .wav files to assets/sounds/.

Needs only Python. Run from the repo root:  python3 games/slash/tools/make-sounds.py

Each sound is a list of samples from -1 to 1, built from a few pieces: tones that slide in pitch (square, triangle
or sine), noise (optionally smoothed to make it duller), and an envelope to shape the volume. The random noise is
seeded, so the files come out the same every time.
"""
import math
import os
import random
import struct
import wave

RATE = 22050
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "assets", "sounds")
rng = random.Random(7)


def tone(seconds, start, end=None, wave_shape="square", duty=0.5, curve=1.0, wobble=(0, 0)):
    """
    A tone sliding from start Hz to end Hz. curve > 1 lingers near the start, < 1 slides early.
    wobble = (rate Hz, depth) warbles the pitch up and down, depth being a fraction of the pitch.
    """
    end = start if end is None else end
    n = int(seconds * RATE)
    phase = 0.0
    out = []
    for i in range(n):
        t = (i / n) ** curve
        rate, depth = wobble
        warble = 1 + depth * math.sin(2 * math.pi * rate * i / RATE)
        phase = (phase + (start + (end - start) * t) * warble / RATE) % 1.0
        if wave_shape == "square":
            out.append(1.0 if phase < duty else -1.0)
        elif wave_shape == "triangle":
            out.append(4 * abs(phase - 0.5) - 1)
        else:
            out.append(math.sin(phase * 2 * math.pi))
    return out


def noise(seconds, smooth=0.0, start_smooth=None):
    """White noise; smooth (0 to 0.99) dulls it, sliding from start_smooth to smooth if given."""
    n = int(seconds * RATE)
    first = smooth if start_smooth is None else start_smooth
    last = 0.0
    out = []
    for i in range(n):
        k = first + (smooth - first) * i / n
        last = last * k + rng.uniform(-1, 1) * (1 - k)
        out.append(last)
    peak = max(1e-9, max(abs(s) for s in out))
    return [s / peak for s in out]


def envelope(samples, attack=0.005, decay_power=1.0, hold=0.0):
    """Quick fade in, an optional hold at full volume (fraction of the length), then a fade out."""
    n = len(samples)
    a = max(1, int(attack * RATE))
    h = int(hold * n)
    out = []
    for i, s in enumerate(samples):
        if i < a:
            v = i / a
        elif i < a + h:
            v = 1.0
        else:
            v = max(0.0, 1 - (i - a - h) / max(1, n - a - h)) ** decay_power
        out.append(s * v)
    return out


def mix(*parts):
    """Adds sounds together, each given as (samples, volume, start seconds)."""
    n = max(int(at * RATE) + len(s) for s, _, at in parts)
    out = [0.0] * n
    for s, vol, at in parts:
        o = int(at * RATE)
        for i, v in enumerate(s):
            out[o + i] += v * vol
    return out


def then(*sounds):
    """One sound after another."""
    return [s for part in sounds for s in part]


def save(name, samples, volume=0.8):
    peak = max(1e-9, max(abs(s) for s in samples))
    data = b"".join(struct.pack("<h", int(max(-1, min(1, s / peak * volume)) * 32767)) for s in samples)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes(data)


def sounds():
    return {
        # players
        "shoot": (envelope(tone(0.09, 1300, 380, duty=0.25, curve=0.6), decay_power=1.5), 0.55),
        "slash": (envelope(noise(0.16, smooth=0.85, start_smooth=0.3), attack=0.02, decay_power=2), 0.6),
        "jump": (envelope(tone(0.13, 260, 620, duty=0.5, curve=0.8), decay_power=0.8), 0.45),
        "doublejump": (envelope(tone(0.15, 420, 980, duty=0.25, curve=0.7), decay_power=0.8), 0.45),
        "hurt": (envelope(mix((tone(0.25, 320, 90, duty=0.4), 0.7, 0), (noise(0.25, smooth=0.6), 0.4, 0)), decay_power=1.2), 0.8),
        "die": (envelope(then(tone(0.12, 520, 400), tone(0.12, 400, 300), tone(0.35, 300, 60, curve=0.7)), decay_power=0.6), 0.75),
        "door": (envelope(mix((tone(0.3, 200, 600, "triangle"), 0.6, 0), (tone(0.3, 300, 900, "sine"), 0.4, 0.04)), hold=0.3), 0.6),
        "pickup": (then(*(envelope(tone(0.06, f, wave_shape="square", duty=0.25), decay_power=0.5) for f in (660, 880, 1100, 1320))), 0.5),
        # teleporters: a warbling sweep with sparkly noise, rising to beam out, falling (and landing) to beam in
        "teleportout": (envelope(mix((tone(0.55, 220, 1700, "sine", curve=1.4, wobble=(28, 0.08)), 0.7, 0),
                                     (tone(0.55, 440, 3400, "square", duty=0.2, curve=1.4, wobble=(28, 0.08)), 0.18, 0),
                                     (noise(0.55, smooth=0.0), 0.12, 0)), attack=0.02, hold=0.55, decay_power=1.5), 0.7),
        "teleportin": (envelope(mix((tone(0.5, 1700, 260, "sine", curve=0.7, wobble=(28, 0.08)), 0.7, 0),
                                    (tone(0.5, 3400, 520, "square", duty=0.2, curve=0.7, wobble=(28, 0.08)), 0.18, 0),
                                    (noise(0.5, smooth=0.0), 0.1, 0),
                                    (envelope(tone(0.12, 140, 60, "triangle"), decay_power=1.5), 0.8, 0.42)),
                                attack=0.02, hold=0.6, decay_power=0.8), 0.7),
        "clear": (then(*(envelope(tone(d, f, wave_shape="square", duty=0.3), hold=0.5, decay_power=0.8)
                         for f, d in ((523, 0.12), (659, 0.12), (784, 0.12), (1047, 0.3), (784, 0.1), (1047, 0.5)))), 0.6),
        # everyone's dead: the sad trombone, three notes sliding down a semitone each and a long wobbly last one
        "wipeout": (then(*(envelope(mix((tone(d, f, f * 0.97, "square", duty=0.45, wobble=w), 0.5, 0),
                                        (tone(d, f / 2, f / 2 * 0.97, "triangle", wobble=w), 0.6, 0)),
                                    attack=0.02, hold=0.7, decay_power=0.7)
                           for f, d, w in ((392, 0.42, (0, 0)), (370, 0.42, (0, 0)), (349, 0.42, (0, 0)), (330, 1.5, (6, 0.025))))), 0.75),
        # monsters
        "hit": (envelope(mix((noise(0.06, smooth=0.3), 0.6, 0), (tone(0.06, 900, 500, duty=0.5), 0.4, 0)), decay_power=2), 0.55),
        "kill": (envelope(mix((tone(0.22, 700, 80, duty=0.5, curve=0.5), 0.6, 0), (noise(0.22, smooth=0.5), 0.4, 0)), decay_power=1.5), 0.7),
        "turret": (envelope(tone(0.14, 600, 200, duty=0.5, curve=0.5), decay_power=1.2), 0.5),
        "fire": (envelope(mix((noise(0.35, smooth=0.92, start_smooth=0.6), 0.8, 0), (tone(0.35, 110, 70, "triangle"), 0.4, 0)),
                          attack=0.03, decay_power=1.3), 0.6),
        # props
        "crate": (envelope(mix((noise(0.08, smooth=0.75), 0.7, 0), (tone(0.08, 180, 120, "triangle"), 0.6, 0)), decay_power=2.5), 0.7),
        "smash": (envelope(mix((noise(0.3, smooth=0.6, start_smooth=0.2), 0.8, 0), (tone(0.15, 160, 70, "triangle"), 0.5, 0)), decay_power=1.6), 0.8),
        "explode": (envelope(mix((noise(0.9, smooth=0.97, start_smooth=0.4), 1.0, 0), (tone(0.6, 90, 30, "sine", curve=0.6), 0.7, 0)),
                             attack=0.003, decay_power=1.8), 0.95),
        # menus
        "click": (envelope(tone(0.04, 1200, 900, duty=0.5), decay_power=2), 0.35),
    }


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for name, (samples, volume) in sounds().items():
        save(name, samples, volume)
        print(f"{name}.wav  {len(samples) / RATE:.2f}s")
