#!/usr/bin/env python3
"""Makes BARRAGE's sound effects: small retro synth sounds, written as 16-bit mono .wav files to assets/sounds/.

Needs only Python. Run from the repo root:  python3 games/barrage/tools/make-sounds.py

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
        # firing: a thump with a short hiss; heavy weapons go deeper
        "fire": (envelope(mix((noise(0.25, smooth=0.8, start_smooth=0.2), 0.7, 0), (tone(0.2, 220, 60, "triangle", curve=0.5), 0.8, 0)),
                          decay_power=1.6), 0.7),
        "bigfire": (envelope(mix((noise(0.5, smooth=0.9, start_smooth=0.3), 0.8, 0), (tone(0.45, 120, 35, "sine", curve=0.5), 1.0, 0)),
                             decay_power=1.3), 0.85),
        # a power-800 shell that slips through the ground: an eerie rising warble
        "ghost": (envelope(mix((tone(0.7, 300, 1200, "sine", curve=1.3, wobble=(9, 0.12)), 0.7, 0),
                               (tone(0.7, 450, 1800, "triangle", curve=1.3, wobble=(9, 0.12)), 0.3, 0)), attack=0.05, hold=0.4), 0.55),
        # blasts
        "explode": (envelope(mix((noise(0.7, smooth=0.96, start_smooth=0.4), 1.0, 0), (tone(0.45, 100, 35, "sine", curve=0.6), 0.7, 0)),
                             attack=0.003, decay_power=1.8), 0.9),
        "bigexplode": (envelope(mix((noise(1.8, smooth=0.985, start_smooth=0.5), 1.0, 0), (tone(1.4, 70, 22, "sine", curve=0.6), 0.9, 0),
                                    (noise(0.3, smooth=0.5), 0.4, 0)), attack=0.004, hold=0.1, decay_power=1.6), 1.0),
        "dirt": (envelope(mix((noise(0.45, smooth=0.9, start_smooth=0.97), 0.8, 0), (tone(0.3, 90, 60, "triangle"), 0.5, 0)),
                          attack=0.02, decay_power=1.4), 0.7),
        "tankdie": (envelope(mix((noise(1.0, smooth=0.97, start_smooth=0.3), 1.0, 0), (tone(0.8, 400, 40, "square", duty=0.4, curve=0.5), 0.35, 0),
                                 (tone(0.8, 120, 30, "sine"), 0.8, 0.05)), attack=0.003, decay_power=1.4), 1.0),
        # edges: a springy boing off rubber, a zip when wrapping round
        "bounce": (envelope(tone(0.3, 180, 520, "triangle", wobble=(30, 0.15)), decay_power=1.2), 0.6),
        "wrap": (envelope(tone(0.15, 1600, 400, "sine", curve=0.6), decay_power=1.0), 0.45),
        # a tank landing after a fall
        "land": (envelope(mix((noise(0.15, smooth=0.85), 0.7, 0), (tone(0.15, 110, 50, "triangle"), 0.7, 0)), decay_power=2), 0.7),
        # turns and rounds
        "turn": (then(envelope(tone(0.07, 660, duty=0.25), decay_power=0.6), envelope(tone(0.1, 990, duty=0.25), decay_power=0.8)), 0.4),
        "win": (then(*(envelope(tone(d, f, wave_shape="square", duty=0.3), hold=0.5, decay_power=0.8)
                       for f, d in ((392, 0.12), (523, 0.12), (659, 0.12), (784, 0.3), (659, 0.1), (784, 0.5)))), 0.6),
        # menus
        "click": (envelope(tone(0.04, 1200, 900, duty=0.5), decay_power=2), 0.35),
        "buy": (then(*(envelope(tone(0.05, f, duty=0.25), decay_power=0.5) for f in (880, 1320, 1760))), 0.45),
        "denied": (envelope(tone(0.2, 160, 140, duty=0.5), hold=0.6), 0.45),
        "tick": (envelope(tone(0.015, 2000, duty=0.5), decay_power=2), 0.2),
        # aiming: a short grinding whirr of the turret turning
        "aim": (envelope(mix((tone(0.06, 140, 170, "square", duty=0.3), 0.5, 0), (noise(0.06, smooth=0.6), 0.35, 0)),
                         attack=0.004, hold=0.3, decay_power=1.5), 0.35),
        # power: a bright rising blip, like charging up
        "power": (envelope(tone(0.05, 520, 780, "triangle", curve=0.7), attack=0.003, decay_power=1.2), 0.35),
        # a splitter breaking apart in the air: a crack and a sparkly chirp
        "split": (envelope(mix((noise(0.12, smooth=0.3), 0.5, 0), (tone(0.25, 900, 1600, "sine", wobble=(25, 0.1)), 0.6, 0.02)),
                           decay_power=1.3), 0.55),
        # a parachute opening: a whoosh that snaps taut
        "chute": (mix((envelope(noise(0.35, smooth=0.5, start_smooth=0.95), attack=0.15, decay_power=1.5), 0.6, 0),
                      (envelope(mix((noise(0.08, smooth=0.3), 0.6, 0), (tone(0.08, 220, 160, "triangle"), 0.6, 0)), decay_power=2), 0.8, 0.22)), 0.6),
    }


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for name, (samples, volume) in sounds().items():
        save(name, samples, volume)
        print(f"{name}.wav  {len(samples) / RATE:.2f}s")
