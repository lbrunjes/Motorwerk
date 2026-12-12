#!/usr/bin/env python3
"""Draws the game's icon (assets/icon.png, shown by discover): player 1 jumping for the goal flag while player 2
waits on the grass, in the game's own colours. Drawn as 32x32 pixels and scaled up to 64x64. No dependencies.

    python3 games/platformer/tools/make-icon.py
"""
import os, struct, zlib

N, SCALE = 32, 2
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "assets", "icon.png")


def hexc(h):
    return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))


SKY_TOP, SKY_BOTTOM = hexc("#1d2b53"), hexc("#3b5b8c")
GRASS, GRASS_DARK, DIRT, SPECK = hexc("#4caf50"), hexc("#3d8b40"), hexc("#6b4a2b"), hexc("#5a3d22")
PLANK, PLANK_DARK = hexc("#b07a42"), hexc("#7d532a")
POLE, KNOB, BASE = hexc("#d8d8d8"), hexc("#f1c40f"), hexc("#555555")
RED, BLUE = hexc("#e74c3c"), hexc("#3498db")
WHITE, BLACK, DARK = (255, 255, 255), hexc("#111111"), hexc("#222222")

px = [[None] * N for _ in range(N)]


def put(x, y, c):
    if 0 <= x < N and 0 <= y < N:
        px[y][x] = c


def rect(x, y, w, h, c):
    for yy in range(y, y + h):
        for xx in range(x, x + w):
            put(xx, yy, c)


def shade(c, k):
    return tuple(max(0, min(255, int(v * k))) for v in c)


# Sky: the game's gradient, top to bottom.
for y in range(N):
    t = y / (N - 1)
    rect(0, y, N, 1, tuple(int(a + (b - a) * t) for a, b in zip(SKY_TOP, SKY_BOTTOM)))
# A few stars in the dark top.
for x, y in [(3, 3), (11, 2), (17, 5), (6, 8)]:
    put(x, y, shade(WHITE, 0.7))

# Ground: grass over speckled dirt.
rect(0, 26, N, 6, DIRT)
rect(0, 26, N, 2, GRASS)
rect(0, 28, N, 1, GRASS_DARK)
for x, y in [(2, 30), (9, 31), (14, 29), (21, 30), (27, 31), (30, 29)]:
    put(x, y, SPECK)

# A one-way platform on the right with the goal flag on it.
rect(20, 13, 12, 2, PLANK)
rect(20, 15, 12, 1, PLANK_DARK)
for x in (21, 25, 29):
    rect(x, 16, 1, 2, PLANK_DARK)
rect(24, 12, 4, 1, BASE)
rect(25, 3, 1, 9, POLE)
put(25, 2, KNOB)
for y in range(4):
    for x in range(5):
        put(26 + x, 3 + y, DARK if (x + y) % 2 else WHITE)


def player(x, y, color, arms_up, look):
    """A player: rounded body (7 wide, 6 tall) with eyes looking one way, arms and stick legs, like PlayerArt."""
    rect(x + 1, y, 5, 6, color)
    rect(x, y + 1, 7, 4, color)
    rect(x + 1, y + 4, 5, 1, shade(color, 0.75))  # belt
    for ex in (x + 1 + look, x + 4 + look):
        rect(ex, y + 1, 2, 2, WHITE)
        put(ex + (1 if look > 0 else 0), y + 2, BLACK)
    if arms_up:
        for dx, dy in [(-1, 2), (-2, 1), (-2, 0), (7, 2), (8, 1), (8, 0)]:
            put(x + dx, y + dy, color)
    else:
        put(x - 1, y + 3, color)
        put(x + 7, y + 3, color)
    rect(x + 2, y + 6, 1, 1, DARK)
    rect(x + 4, y + 6, 1, 1, DARK)
    rect(x + 1, y + 7, 2, 1, DARK)
    rect(x + 4, y + 7, 2, 1, DARK)


# Player 2 waits on the grass, looking up; player 1 is mid-jump towards the flag, with dust where they took off.
player(3, 18, BLUE, False, 1)
player(12, 8, RED, True, 1)
for x, y in [(10, 25), (12, 24), (14, 25)]:
    put(x, y, shade(WHITE, 0.85))


def save_png(path):
    size = N * SCALE
    rows = b""
    for y in range(size):
        rows += b"\x00" + b"".join(bytes(px[y // SCALE][x // SCALE]) + b"\xff" for x in range(size))

    def chunk(kind, data):
        body = kind + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b"")
    with open(path, "wb") as f:
        f.write(png)


save_png(OUT)
print("wrote", os.path.normpath(OUT))
