#!/usr/bin/env python3
"""Draws the //SLASH// sprite sheets: the monsters (turret, walker, patroller, drone) and the players, plus the
game's icon (assets/icon.png: player 1 mid-slash, shown by discover).

Each sheet is a grid of pixel-art frames (the game draws them twice as big), one row per action and 5 frames per
action, plus a JSON file in the engine's grid format naming the animations. Everything faces right; the game flips
the sprite to face left. Feet sit on the bottom row of each frame.

Monsters are 24x24 frames in assets/monsters/. Players are 48x32 frames in assets/hero/: one sheet per player
colour (p1.png ... p8.png) sharing hero.json. The players' last row is their gun and arm, drawn by the game
rotated to where they aim: its shoulder is the middle of the frame.

Run from the repo root:  python3 games/slash/tools/make-sprites.py [--preview preview.png]
Only needs the Python standard library.
"""
import json, math, os, struct, sys, zlib

CELL = 24
FRAMES = 5
ASSETS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "assets")
OUT = os.path.join(ASSETS, "monsters")
HERO_OUT = os.path.join(ASSETS, "hero")

OUTLINE = (26, 18, 30, 255)
WHITE = (255, 255, 255, 255)
BLACK = (20, 16, 24, 255)
CLEAR = (0, 0, 0, 0)


class Canvas:
    """A small RGBA image with the drawing helpers the monsters need."""

    def __init__(self, w, h):
        self.w, self.h = w, h
        self.px = [[CLEAR] * w for _ in range(h)]

    def set(self, x, y, c):
        if 0 <= x < self.w and 0 <= y < self.h and c is not None:
            self.px[y][x] = c

    def get(self, x, y):
        return self.px[y][x] if 0 <= x < self.w and 0 <= y < self.h else CLEAR

    def rect(self, x, y, w, h, c):
        for yy in range(y, y + h):
            for xx in range(x, x + w):
                self.set(xx, yy, c)

    def blob(self, x, y, w, h, c, shade=None, light=None):
        """A rectangle with its corners cut off, shaded on the bottom and lit on the top left."""
        for yy in range(y, y + h):
            for xx in range(x, x + w):
                corner = (xx in (x, x + w - 1)) and (yy in (y, y + h - 1))
                if not corner:
                    self.set(xx, yy, c)
        if shade:
            for xx in range(x + 1, x + w - 1):
                self.set(xx, y + h - 1, shade)
            for xx in range(x, x + w):
                if (xx, y + h - 2) != (x, y + h - 2) and (xx, y + h - 2) != (x + w - 1, y + h - 2):
                    self.set(xx, y + h - 2, shade)
        if light:
            self.set(x + 1, y + 1, light)
            self.set(x + 2, y + 1, light)
            self.set(x + 1, y + 2, light)

    def line(self, x0, y0, x1, y1, c, width=1):
        """A straight line, width pixels thick."""
        steps = max(abs(x1 - x0), abs(y1 - y0), 1)
        for i in range(steps + 1):
            x = round(x0 + (x1 - x0) * i / steps)
            y = round(y0 + (y1 - y0) * i / steps)
            self.rect(x, y, width, width, c)

    def outline(self):
        """Adds a dark outline around everything drawn so far (pixel-art style)."""
        solid = [[self.px[y][x][3] > 0 for x in range(self.w)] for y in range(self.h)]
        for y in range(self.h):
            for x in range(self.w):
                if solid[y][x]:
                    continue
                if any(0 <= x + dx < self.w and 0 <= y + dy < self.h and solid[y + dy][x + dx]
                       for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                    self.px[y][x] = OUTLINE

    def whiten(self):
        """Every drawn pixel turns white: the flash when a monster is hit."""
        for y in range(self.h):
            for x in range(self.w):
                if self.px[y][x][3] > 0 and self.px[y][x] != OUTLINE:
                    self.px[y][x] = WHITE

    def fade(self, alpha):
        for y in range(self.h):
            for x in range(self.w):
                r, g, b, a = self.px[y][x]
                self.px[y][x] = (r, g, b, min(a, alpha))

    def shifted(self, dx, dy):
        out = Canvas(self.w, self.h)
        for y in range(self.h):
            for x in range(self.w):
                out.set(x + dx, y + dy, self.px[y][x])
        return out

    def paste(self, other, ox, oy):
        for y in range(other.h):
            for x in range(other.w):
                if other.px[y][x][3] > 0:
                    self.set(ox + x, oy + y, other.px[y][x])

    def save_png(self, path, scale=1):
        rows = b""
        for y in range(self.h * scale):
            line = bytearray([0])
            for x in range(self.w * scale):
                line.extend(self.px[y // scale][x // scale])
            rows += bytes(line)
        def chunk(kind, data):
            body = kind + data
            return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xffffffff)
        png = b"\x89PNG\r\n\x1a\n"
        png += chunk(b"IHDR", struct.pack(">IIBBBBB", self.w * scale, self.h * scale, 8, 6, 0, 0, 0))
        png += chunk(b"IDAT", zlib.compress(rows, 9))
        png += chunk(b"IEND", b"")
        with open(path, "wb") as f:
            f.write(png)


def eye(c, x, y, look, size=4, pupil=BLACK):
    """A white eye (size x size) with a 2x2 pupil; look is -1 (back), 0 (middle) or 1 (forward)."""
    c.rect(x, y, size, size, WHITE)
    px = x + (size - 2) // 2 + look
    c.rect(max(x, min(px, x + size - 2)), y + 1, 2, 2, pupil)


def x_eye(c, x, y, color=BLACK):
    for i in range(3):
        c.set(x + i, y + i, color)
        c.set(x + 2 - i, y + i, color)


def particles(c, seed, count, colors, area):
    """A few scattered pixels (sparks, dust or smoke) inside area = (x, y, w, h), the same every run."""
    x0, y0, w, h = area
    for i in range(count):
        n = (seed * 7919 + i * 104729) % 9973
        c.set(x0 + n % w, y0 + (n // w) % h, colors[i % len(colors)])


# --- Walker: an orange blob that marches on and falls off edges ------------------------------------------------

W_BODY, W_SHADE, W_LIGHT = (230, 126, 34, 255), (178, 84, 22, 255), (255, 178, 96, 255)
LEGS = (62, 52, 66, 255)
MOUTH = (120, 28, 34, 255)


def walker_body(c, dx=0, dy=0, look=1, mouth="smile", eyes="open"):
    c.blob(4 + dx, 9 + dy, 16, 11, W_BODY, W_SHADE, W_LIGHT)
    if eyes == "open":
        eye(c, 13 + dx, 11 + dy, look, 5)
    elif eyes == "squint":
        c.rect(13 + dx, 13 + dy, 5, 1, BLACK)
    elif eyes == "x":
        x_eye(c, 14 + dx, 11 + dy)
    elif eyes == "wide":
        c.rect(13 + dx, 10 + dy, 5, 6, WHITE)
        c.set(16 + dx, 11 + dy, BLACK)
    if mouth == "smile":
        c.rect(15 + dx, 17 + dy, 3, 1, MOUTH)
    elif mouth == "open":
        c.rect(15 + dx, 16 + dy, 3, 3, MOUTH)
    elif mouth == "flat":
        c.rect(14 + dx, 17 + dy, 4, 1, MOUTH)


def walker(action, t):
    c = Canvas(CELL, CELL)
    if action == "walk":
        phase = t / FRAMES * 2 * math.pi
        step = round(2 * math.sin(phase))
        bob = 1 if t in (1, 3) else 0
        for leg_x, off in ((7, step), (14, -step)):
            c.rect(leg_x + off, 20, 2, 3, LEGS)
            c.rect(leg_x + off, 23, 3, 1, LEGS)
        c.rect(2, 14 + bob - step // 2, 2, 2, W_SHADE)  # arm swinging the other way to the legs
        walker_body(c, dy=bob)
    elif action == "fall":
        wobble = [-1, 0, 1, 0, -1][t]
        flap = 1 if t % 2 else 0
        c.rect(5 + wobble, 20, 2, 3, LEGS)   # legs dangling apart
        c.rect(3 + wobble, 23, 2, 1, LEGS)
        c.rect(17 + wobble, 20, 2, 3, LEGS)
        c.rect(19 + wobble, 23, 2, 1, LEGS)
        c.rect(1 + wobble, 5 + flap, 2, 5, W_SHADE)  # arms flailing above its head
        c.rect(21 + wobble, 6 - flap, 2, 5, W_SHADE)
        walker_body(c, dx=wobble, dy=-1, mouth="open", eyes="wide")
    elif action == "hurt":
        for leg_x in (7, 14):
            c.rect(leg_x, 20, 2, 3, LEGS)
            c.rect(leg_x, 23, 3, 1, LEGS)
        walker_body(c, dx=-1 if t % 2 else 0, eyes="squint", mouth="open")
        if t in (0, 2):
            c.whiten()
    elif action == "die":
        if t == 0:
            for leg_x in (7, 14):
                c.rect(leg_x, 20, 2, 4, LEGS)
            walker_body(c, eyes="squint", mouth="open")
        elif t == 1:
            c.blob(2, 13, 20, 9, W_BODY, W_SHADE, W_LIGHT)
            c.rect(6, 22, 3, 2, LEGS)
            c.rect(15, 22, 3, 2, LEGS)
            x_eye(c, 15, 15)
        elif t == 2:
            c.blob(1, 17, 22, 6, W_BODY, W_SHADE)
            c.rect(0, 23, 24, 1, W_SHADE)
            x_eye(c, 15, 18)
        else:
            top = 20 if t == 3 else 22
            c.blob(0, top, 24, 24 - top, W_SHADE)
            particles(c, t, 6, [W_LIGHT, (255, 240, 200, 255)], (2, 10 - t * 2, 20, 8))
        c.outline()
        if t >= 3:
            c.fade(200 if t == 3 else 110)
        return c
    c.outline()
    return c


# --- Patroller: a red guard in a helmet with a lamp; it turns round at edges -----------------------------------

P_BODY, P_SHADE, P_LIGHT = (192, 57, 43, 255), (138, 34, 30, 255), (236, 100, 84, 255)
HELMET, HELMET_SHADE, HELMET_LIGHT = (160, 170, 184, 255), (100, 110, 126, 255), (214, 222, 232, 255)
LAMP_ON, LAMP_OFF, LAMP_RED = (255, 224, 80, 255), (120, 100, 44, 255), (255, 70, 70, 255)
BOOTS = (48, 40, 52, 255)


def helmet(c, dx=0, dy=0, lamp=LAMP_ON):
    c.rect(7 + dx, 6 + dy, 10, 1, HELMET)
    c.rect(5 + dx, 7 + dy, 14, 2, HELMET)
    c.rect(4 + dx, 9 + dy, 16, 2, HELMET_SHADE)  # the rim
    c.rect(7 + dx, 7 + dy, 3, 1, HELMET_LIGHT)
    c.rect(11 + dx, 4 + dy, 2, 2, lamp)


def patroller_body(c, dx=0, dy=0, look=1, lamp=LAMP_ON, eyes="open", hat=True):
    c.blob(5 + dx, 10 + dy, 14, 10, P_BODY, P_SHADE, P_LIGHT)
    c.rect(6 + dx, 16 + dy, 12, 1, P_SHADE)  # a belt
    c.set(12 + dx, 16 + dy, LAMP_ON)
    if eyes == "open":
        eye(c, 13 + dx, 11 + dy, look, 4)
    elif eyes == "squint":
        c.rect(13 + dx, 12 + dy, 4, 1, BLACK)
    elif eyes == "x":
        x_eye(c, 13 + dx, 11 + dy)
    if hat:
        helmet(c, dx, dy, lamp)


def patroller(action, t):
    c = Canvas(CELL, CELL)
    boots = lambda a, b: (c.rect(7 + a, 20, 3, 3, BOOTS), c.rect(7 + a, 23, 4, 1, BOOTS),
                          c.rect(14 + b, 20, 3, 3, BOOTS), c.rect(14 + b, 23, 4, 1, BOOTS))
    if action == "hop":
        # It moves in careful little hops: launch (stretched), rise and tuck, drop, then land (squashed).
        # The game plays this once per hop and holds the landing frame while it waits to hop again.
        lamp = LAMP_ON if t % 2 == 0 else LAMP_OFF
        if t == 0:
            c.rect(8, 19, 3, 4, BOOTS)
            c.rect(13, 19, 3, 4, BOOTS)
            c.rect(8, 23, 4, 1, BOOTS)
            c.rect(13, 23, 4, 1, BOOTS)
            c.blob(6, 8, 12, 12, P_BODY, P_SHADE, P_LIGHT)   # stretched tall and thin
            c.rect(7, 15, 10, 1, P_SHADE)
            eye(c, 12, 10, 1, 4)
            helmet(c, 0, -2, lamp)
        elif t in (1, 2):
            lift = 3 if t == 1 else 4
            c.rect(8, 18 - lift + 2, 3, 2, BOOTS)              # boots tucked up under it
            c.rect(14, 18 - lift + 2, 3, 2, BOOTS)
            patroller_body(c, dy=-lift + 2, lamp=lamp)
        elif t == 3:
            boots(-1, 1)                                       # legs reaching for the ground
            patroller_body(c, dy=-1, lamp=lamp)
        else:
            c.rect(5, 21, 4, 2, BOOTS)                         # landed: squashed wide and low
            c.rect(15, 21, 4, 2, BOOTS)
            c.rect(4, 23, 6, 1, BOOTS)
            c.rect(14, 23, 6, 1, BOOTS)
            c.blob(3, 13, 18, 9, P_BODY, P_SHADE, P_LIGHT)
            c.rect(4, 18, 16, 1, P_SHADE)
            eye(c, 14, 14, 1, 4)
            helmet(c, 0, 4, lamp)
    elif action == "turn":
        # stops, looks forward, back, then over its shoulder, ready to walk the other way
        boots(0, 0)
        look = [1, 1, 0, -1, -1][t]
        patroller_body(c, look=look, lamp=LAMP_ON if t % 2 == 0 else LAMP_OFF)
        if t >= 2:  # a little "?" over its head
            q = (255, 224, 80, 255)
            for x, y in ((19, 0), (20, 0), (21, 1), (20, 2), (20, 4)):
                c.set(x, y, q)
    elif action == "hurt":
        boots(0, 0)
        patroller_body(c, dx=-1 if t % 2 else 0, eyes="squint", lamp=LAMP_RED)
        if t in (0, 2):
            c.whiten()
    elif action == "die":
        hat_lift = [0, -4, -8, -13, -20][t]
        hat_tilt = [0, -1, -2, -3, -4][t]
        if t == 0:
            boots(0, 0)
            patroller_body(c, eyes="x", lamp=LAMP_RED)
        else:
            top = [10, 13, 17, 20, 21][t]
            c.blob(4 - min(t, 2), top, 16 + 2 * min(t, 2), 24 - top, P_BODY if t < 3 else P_SHADE, P_SHADE)
            if t < 3:
                x_eye(c, 13, top + 1)
            hat = Canvas(CELL, CELL)
            helmet(hat, lamp=LAMP_OFF)
            c.paste(hat.shifted(hat_tilt, hat_lift), 0, 0)
            if t >= 3:
                particles(c, t, 5, [(255, 240, 200, 255), P_LIGHT], (3, 12, 18, 6))
        c.outline()
        if t == 4:
            c.fade(120)
        return c
    c.outline()
    return c


# --- Turret: a robot gun on a post that fires every few seconds ------------------------------------------------

T_BASE, T_BASE_SHADE = (93, 109, 126, 255), (58, 70, 84, 255)
T_HEAD, T_HEAD_LIGHT, T_HEAD_SHADE = (138, 151, 164, 255), (190, 200, 210, 255), (100, 112, 124, 255)
BARREL, BARREL_LIGHT = (44, 62, 80, 255), (80, 100, 120, 255)
LENS, LENS_HOT = (255, 64, 64, 255), (255, 200, 160, 255)
LED_ON, LED_OFF = (90, 230, 120, 255), (40, 90, 60, 255)
FLASH, FLASH_CORE = (255, 214, 90, 255), (255, 250, 210, 255)
SMOKE, SMOKE_LIGHT = (140, 140, 150, 220), (190, 190, 200, 160)


def turret_base(c):
    c.rect(3, 22, 18, 2, T_BASE_SHADE)
    c.rect(5, 17, 14, 5, T_BASE)
    c.rect(5, 17, 14, 1, T_HEAD_SHADE)
    for x in (7, 16):
        c.set(x, 19, T_BASE_SHADE)  # bolts


def turret_head(c, dx=0, dy=0, recoil=0, lens=LENS, scan=0, led=LED_ON):
    c.rect(17 + dx - recoil, 4 + dy, 7, 3, BARREL)     # barrel along the top, so bullets fly at head height
    c.rect(17 + dx - recoil, 4 + dy, 7, 1, BARREL_LIGHT)
    c.blob(6 + dx, 3 + dy, 12, 14, T_HEAD, T_HEAD_SHADE, T_HEAD_LIGHT)
    c.rect(11 + dx, 8 + dy, 5, 3, BLACK)                # the lens housing
    c.rect(12 + dx, 9 + dy, 3, 1, lens)
    c.set(12 + dx + scan, 8 + dy, LENS_HOT if lens == LENS else lens)
    c.set(8 + dx, 14 + dy, led)


def turret(action, t):
    c = Canvas(CELL, CELL)
    if action == "idle":
        turret_base(c)
        turret_head(c, scan=[0, 1, 2, 1, 0][t], led=LED_ON if t < 2 else LED_OFF)
    elif action == "shoot":
        turret_base(c)
        recoil = [0, 2, 1, 0, 0][t]
        turret_head(c, recoil=recoil, lens=LENS_HOT if t < 2 else LENS)
        c.outline()
        if t == 1:  # muzzle flash
            c.rect(21, 3, 3, 5, FLASH)
            c.rect(22, 4, 2, 3, FLASH_CORE)
            c.set(20, 2, FLASH)
            c.set(20, 8, FLASH)
        elif t == 2:
            c.rect(22, 4, 2, 3, FLASH)
        elif t >= 3:  # smoke drifting up
            y = 2 if t == 3 else 0
            c.rect(20, y, 3, 2, SMOKE if t == 3 else SMOKE_LIGHT)
            c.set(23, y + 1, SMOKE_LIGHT)
        return c
    elif action == "hurt":
        turret_base(c)
        turret_head(c, dx=-1 if t % 2 else 1, lens=LENS_HOT, led=LENS)
        if t in (0, 2):
            c.whiten()
    elif action == "die":
        turret_base(c)
        if t == 0:
            turret_head(c, lens=BLACK, led=LED_OFF)
            c.outline()
            particles(c, 1, 5, [FLASH, FLASH_CORE], (4, 1, 18, 8))
            return c
        if t == 1:
            turret_head(c, dx=-1, dy=2, recoil=2, lens=BLACK, led=LED_OFF)
        elif t == 2:
            c.blob(6, 9, 12, 8, T_HEAD_SHADE, T_BASE_SHADE)  # the head drops onto the post
            c.rect(16, 13, 6, 2, BARREL)
        else:
            c.rect(5, 15, 5, 2, T_HEAD_SHADE)   # bits of broken head
            c.rect(14, 15, 4, 2, T_HEAD_SHADE)
            c.rect(19, 21, 4, 2, BARREL)
        c.outline()
        if t >= 2:
            sy = [0, 0, 4, 1, -2][t]
            c.rect(9, max(0, sy + 2), 4, 3, SMOKE)
            c.rect(12, max(0, sy), 3, 3, SMOKE_LIGHT)
            particles(c, t, 4, [FLASH, SMOKE_LIGHT], (3, 4, 18, 10))
        if t == 4:
            c.fade(170)
        return c
    c.outline()
    return c


# --- Drone: a grumpy flying robot that hunts players and breathes fire out of its face ------------------------

D_BODY, D_SHADE, D_LIGHT = (72, 96, 120, 255), (44, 60, 80, 255), (120, 150, 178, 255)
D_FACE = (196, 208, 220, 255)
BROW = (30, 22, 30, 255)
ROTOR, BLUR = (60, 66, 76, 255), (170, 180, 192, 150)
NOZZLE, NOZZLE_HOT = (40, 40, 48, 255), (255, 150, 60, 255)
FIRE_OUT, FIRE_MID, FIRE_CORE = (230, 70, 30, 255), (255, 150, 40, 255), (255, 236, 140, 255)


def drone_rotors(c, dy, spin):
    """Two arms up to propellers; spin is 0-4, and the blades blur at different lengths as they turn."""
    for hub in (6, 17):
        c.rect(hub, 7 + dy, 1, 3, ROTOR)
        half = 4 if spin is None else [5, 3, 1, 3, 5][spin]
        c.rect(hub - half, 6 + dy, half * 2 + 1, 1, BLUR if spin in (1, 3) else ROTOR)
        c.set(hub, 6 + dy, ROTOR)


def drone_body(c, dy=0, eyes="open", nozzle=NOZZLE):
    c.blob(3, 10 + dy, 18, 10, D_BODY, D_SHADE, D_LIGHT)
    c.rect(10, 11 + dy, 9, 7, D_FACE)                      # the face plate, at the front
    if eyes == "open":
        for ex in (11, 15):
            c.rect(ex, 14 + dy, 3, 3, WHITE)
            c.rect(ex + 2, 15 + dy, 1, 2, BLACK)  # glaring forward
    elif eyes == "squint":
        c.rect(11, 15 + dy, 3, 1, BLACK)
        c.rect(15, 15 + dy, 3, 1, BLACK)
    elif eyes == "x":
        x_eye(c, 11, 14 + dy)
        x_eye(c, 15, 14 + dy)
    # grumpy eyebrows: thick, and slanting down towards the middle
    for x, y in ((10, 11), (11, 11), (12, 12), (13, 13), (19, 11), (18, 11), (17, 12), (16, 13)):
        c.rect(x, y + dy, 1, 2 if x in (11, 12, 17, 18) else 1, BROW)
    c.rect(13, 18 + dy, 3, 1, BROW)                          # a frown
    c.set(12, 19 + dy, BROW)
    c.set(16, 19 + dy, BROW)
    c.rect(20, 15 + dy, 3, 2, nozzle)                         # the nozzle the fire comes out of
    c.rect(6, 20 + dy, 1, 2, D_SHADE)                         # little legs
    c.rect(16, 20 + dy, 1, 2, D_SHADE)


def drone(action, t):
    c = Canvas(CELL, CELL)
    bob = [0, -1, 0, 1, 0][t]
    if action == "fly":
        drone_rotors(c, bob, t)
        drone_body(c, bob)
        c.set(5, 12 + bob, LAMP_RED if t < 3 else LAMP_OFF)   # a blinking light on its side
    elif action == "shoot":
        drone_rotors(c, 0, t)
        drone_body(c, -1 if t in (1, 2) else 0, nozzle=NOZZLE_HOT if t < 4 else NOZZLE)
        c.outline()
        # fire roaring out of its face, biggest in the middle frames
        length = [1, 3, 3, 2, 0][t]
        for i in range(length):
            x = 21 + i
            c.rect(x, 13, 1, 6, FIRE_OUT)
            c.rect(x, 14, 1, 4, FIRE_MID)
            c.rect(x, 15, 1, 2, FIRE_CORE)
        if t == 0:
            c.set(22, 15, FIRE_MID)
        return c
    elif action == "hurt":
        drone_rotors(c, 0, t)
        drone_body(c, 1 if t % 2 else 0, eyes="squint")
        if t in (0, 2):
            c.whiten()
    elif action == "die":
        drop = [0, 2, 5, 8, 10][t]
        drone_rotors(c, drop, None)                           # rotors stopped
        drone_body(c, drop, eyes="x", nozzle=NOZZLE)
        c.outline()
        particles(c, t, 3 + t, [FLASH, SMOKE_LIGHT, SMOKE], (4, max(0, drop + 2), 16, 8))
        if t >= 3:
            c.fade(200 if t == 3 else 110)
        return c
    c.outline()
    return c


# --- Players: a ninja-ish hero with a bandana, a sword for slashing and a blaster -------------------------------

HW, HH = 48, 32  # player frames are wider than monsters, to leave room for the sword swing
SKIN, SKIN_SHADE = (255, 214, 170, 255), (222, 168, 126, 255)
HAIR = (66, 42, 34, 255)
PANTS, PANTS_SHADE = (56, 62, 98, 255), (38, 42, 70, 255)
BOOT = (38, 30, 36, 255)
BELT, BUCKLE = (44, 32, 30, 255), (255, 200, 60, 255)
BLADE, BLADE_EDGE, HILT = (226, 236, 246, 255), (150, 170, 192, 255), (130, 84, 40, 255)
TRAIL, TRAIL_FADE = (200, 240, 255, 200), (200, 240, 255, 110)
GUN, GUN_LIGHT, GUN_DARK = (58, 62, 74, 255), (110, 118, 134, 255), (32, 34, 42, 255)

PLAYER_COLORS = ["#ff5c5c", "#4ea8ff", "#6ee06e", "#ffd84a", "#c070ff", "#ff9a3c", "#40e0e0", "#ff70b0"]


def palette(hex_color):
    """A player's shirt colour with a darker shade and a lighter highlight."""
    r, g, b = (int(hex_color[i:i + 2], 16) for i in (1, 3, 5))
    return ((r, g, b, 255), tuple(int(v * 0.66) for v in (r, g, b)) + (255,),
            tuple(int(v + (255 - v) * 0.45) for v in (r, g, b)) + (255,))


def hero_figure(c, pal, dy=0, lean=0, torso=9, legs=((0, 0), (0, 0)), back_arm="down", tails=0, eyes="open",
                mouth=False):
    """
    The hero facing right, without their front arm (the gun or sword arm is drawn separately).
    dy pushes the head and body down (crouching), lean shifts them sideways, torso is the body's height,
    legs are (sideways, lift) for the front and back leg, back_arm is down / forward / back / up.
    """
    shirt, shade, light = pal
    head_top = 4 + dy
    torso_top = 13 + dy
    torso_bottom = torso_top + torso - 1
    x = lean

    # the back arm, behind the body
    shoulder = torso_top + 1
    if back_arm == "down":
        c.rect(18 + x, shoulder, 2, 6, shade)
        c.rect(18 + x, shoulder + 6, 2, 2, SKIN_SHADE)
    elif back_arm == "forward":
        c.line(19 + x, shoulder, 22 + x, shoulder + 5, shade, 2)
        c.rect(22 + x, shoulder + 6, 2, 2, SKIN_SHADE)
    elif back_arm == "back":
        c.line(18 + x, shoulder, 15 + x, shoulder + 5, shade, 2)
        c.rect(14 + x, shoulder + 6, 2, 2, SKIN_SHADE)
    elif back_arm == "up":
        c.line(18 + x, shoulder, 16 + x, shoulder - 6, shade, 2)
        c.rect(15 + x, shoulder - 8, 2, 2, SKIN_SHADE)

    # legs and boots
    for hip, (dx, lift), color in ((20, legs[1], PANTS_SHADE), (25, legs[0], PANTS)):
        top = torso_bottom + 1
        bottom = 28 - lift
        c.rect(hip + dx, top, 4, max(1, bottom - top + 1), color)
        c.rect(hip + dx, 29 - lift, 4, 3, BOOT)
        c.set(hip + dx + 4, 31 - lift, BOOT)  # the toe points forward

    # body: shirt, a highlight on the front, a belt with a gold buckle
    c.rect(19 + x, torso_top, 11, torso, shirt)
    c.rect(19 + x, torso_top, 2, torso, shade)
    c.rect(27 + x, torso_top, 2, 2, light)
    c.rect(19 + x, torso_bottom, 11, 1, BELT)
    c.set(25 + x, torso_bottom, BUCKLE)
    c.rect(23 + x, torso_top - 1, 3, 1, SKIN_SHADE)  # neck

    # head: hair, face, a bandana in the player's colour whose tails flutter behind
    c.rect(20 + x, head_top, 9, 8, SKIN)
    c.rect(20 + x, head_top, 9, 3, HAIR)
    c.rect(20 + x, head_top + 3, 2, 3, HAIR)
    c.set(23 + x, head_top - 1, HAIR)
    c.set(26 + x, head_top - 1, HAIR)
    c.rect(20 + x, head_top + 3, 9, 1, shirt)
    wave = [0, 1, 0, -1, 0][tails % 5]
    c.rect(17 + x, head_top + 3, 3, 1, shirt)
    c.rect(15 + x, head_top + 4 + wave, 3, 1, shade)
    if eyes == "open":
        c.rect(26 + x, head_top + 4, 1, 2, BLACK)
    elif eyes == "shut":
        c.rect(25 + x, head_top + 5, 2, 1, BLACK)
    elif eyes == "squint":
        c.set(25 + x, head_top + 4, BLACK)
        c.set(26 + x, head_top + 5, BLACK)
    elif eyes == "x":
        x_eye(c, 25 + x, head_top + 4)
    c.rect(26 + x, head_top + 7, 2 if mouth else 1, 1 if not mouth else 1, (150, 70, 60, 255))
    return torso_top


def front_arm(c, pal, shoulder, hand):
    """The arm nearest us, from the shoulder to a hand."""
    c.line(shoulder[0], shoulder[1], hand[0], hand[1], pal[0], 2)
    c.rect(hand[0], hand[1], 2, 2, SKIN)


def sword(c, hand, tip):
    """A sword held at hand, pointing at tip."""
    c.line(hand[0], hand[1], tip[0], tip[1], BLADE, 1)
    c.set(tip[0], tip[1], BLADE_EDGE)
    c.rect(hand[0] - 1, hand[1] - 1, 3, 3, HILT)


def trail(c, cx, cy, r0, r1, a0, a1, color):
    """The bright arc a sword swing leaves: a ring between radii r0 and r1 from angle a0 to a1 (degrees)."""
    for a in range(a0, a1 + 1, 3):
        for r in range(r0, r1 + 1):
            c.set(round(cx + r * math.cos(math.radians(a))), round(cy + r * math.sin(math.radians(a))), color)


def hero(pal, action, t):
    c = Canvas(HW, HH)
    if action == "idle":
        breathe = [0, 0, 1, 1, 0][t]
        hero_figure(c, pal, dy=breathe, torso=9 - breathe, tails=t, eyes="shut" if t == 4 else "open")
    elif action == "run":
        legs = [((2, 0), (-2, 2)), ((1, 1), (-1, 0)), ((-2, 2), (2, 0)), ((-1, 0), (1, 1)), ((0, 1), (0, 0))][t]
        arm = ["forward", "down", "back", "down", "forward"][t]
        bob = [0, 1, 0, 1, 0][t]
        hero_figure(c, pal, dy=bob, torso=9 - bob, legs=legs, back_arm=arm, tails=t + 1)
    elif action == "jump":
        if t == 0:
            hero_figure(c, pal, dy=2, torso=8, legs=((1, 0), (-1, 0)), back_arm="back")
        elif t == 1:
            hero_figure(c, pal, dy=-1, legs=((0, 0), (0, 0)), back_arm="up", tails=2)
        else:
            hero_figure(c, pal, dy=-1, legs=((2, 3), (-1, 1)), back_arm="up", tails=t)
    elif action == "fall":
        hero_figure(c, pal, legs=((2, [0, 1, 0, 1, 0][t]), (-2, [1, 0, 1, 0, 1][t])), back_arm="up", tails=t + 2,
                    mouth=True)
    elif action == "duck":
        dy = [2, 4, 6, 8, 9][t]
        torso = [9, 8, 7, 6, 6][t]
        spread = min(t, 2)
        hero_figure(c, pal, dy=dy, torso=torso, legs=((spread, 0), (-spread, 0)), tails=t)
    elif action == "climb":
        up = t in (0, 1)
        hero_figure(c, pal, legs=((0, 3 if up else 0), (0, 0 if up else 3)), back_arm="up" if up else "down", tails=t)
        front_arm(c, pal, (26, 14), (28, 8 if not up else 12))
    elif action == "slash":
        hero_figure(c, pal, lean=[-1, 0, 1, 1, 0][t], legs=((2, 0), (-2, 0)), back_arm="back", tails=t + 1,
                    mouth=t == 2)
        shoulder = (26 + [-1, 0, 1, 1, 0][t], 14)
        if t == 0:      # wind up: sword raised behind the head
            front_arm(c, pal, shoulder, (22, 8))
            sword(c, (22, 8), (15, 1))
        elif t == 1:    # over the top
            front_arm(c, pal, shoulder, (28, 7))
            sword(c, (28, 7), (32, 0))
            trail(c, 26, 16, 12, 14, -100, -60, TRAIL)
        elif t == 2:    # the big swing in front
            trail(c, 26, 16, 13, 19, -70, 60, TRAIL)
            front_arm(c, pal, shoulder, (31, 15))
            sword(c, (31, 15), (44, 15))
        elif t == 3:    # follow through, the arc fading
            trail(c, 26, 16, 13, 19, -20, 75, TRAIL_FADE)
            front_arm(c, pal, shoulder, (30, 19))
            sword(c, (30, 19), (40, 28))
        else:           # back to ready
            front_arm(c, pal, shoulder, (28, 19))
            sword(c, (28, 19), (34, 27))
    elif action == "hurt":
        hero_figure(c, pal, lean=-2 if t % 2 == 0 else -1, legs=((2, 0), (-2, 1)), back_arm="up", eyes="squint",
                    mouth=True, tails=t)
        if t in (0, 2):
            c.whiten()
    elif action == "die":
        if t == 0:
            hero_figure(c, pal, lean=-2, legs=((2, 0), (-2, 1)), back_arm="up", eyes="x", mouth=True)
        elif t == 1:
            hero_figure(c, pal, dy=7, torso=7, legs=((3, 0), (-3, 0)), back_arm="down", eyes="x")
        else:
            # lying on their back, then fading away with a few sparkles
            shirt, shade, _ = pal
            c.rect(10, 28, 8, 3, PANTS)
            c.rect(7, 28, 3, 3, BOOT)
            c.rect(18, 27, 11, 4, shirt)
            c.rect(18, 30, 11, 1, shade)
            c.rect(29, 25, 7, 6, SKIN)
            c.rect(34, 25, 2, 6, HAIR)
            x_eye(c, 30, 26)
            c.rect(36, 27, 3, 1, shirt)
            if t >= 3:
                particles(c, t, 6, [(255, 250, 200, 255), pal[2]], (16, 12 - (t - 3) * 6, 18, 10))
        c.outline()
        if t >= 3:
            c.fade(170 if t == 3 else 80)
        return c
    elif action == "warpout":
        return warp(pal, t)
    elif action == "warpin":
        return warp(pal, 4 - t)
    elif action == "gun":
        # the arm and blaster, pointing right from the shoulder in the middle of the frame;
        # frames 1-4 are a shot: recoil, a muzzle flash, then smoke
        recoil = [0, 2, 1, 0, 0][t]
        cx, cy = HW // 2, HH // 2
        c.rect(cx - 1, cy - 1, 5 - recoil, 2, pal[0])           # upper arm
        c.rect(cx + 4 - recoil, cy - 2, 2, 3, SKIN)              # hand
        c.rect(cx + 5 - recoil, cy - 3, 8, 3, GUN)
        c.rect(cx + 5 - recoil, cy - 3, 8, 1, GUN_LIGHT)
        c.rect(cx + 13 - recoil, cy - 2, 4, 2, GUN_DARK)          # barrel
        c.rect(cx + 6 - recoil, cy, 2, 3, GUN_DARK)               # grip
        c.outline()
        muzzle = cx + 17 - recoil
        if t == 1:
            c.rect(muzzle, cy - 4, 4, 6, FLASH)
            c.rect(muzzle, cy - 3, 3, 4, FLASH_CORE)
        elif t == 2:
            c.rect(muzzle, cy - 3, 2, 4, FLASH)
        elif t == 3:
            c.rect(muzzle + 1, cy - 4, 2, 2, SMOKE_LIGHT)
        return c
    c.outline()
    return c


WARP, WARP_CORE = (90, 230, 255, 255), (230, 255, 255, 255)


def warp(pal, t):
    """
    Teleporting out, frame by frame: the player tints to the teleporter's cyan, breaks into scanlines, collapses
    into a beam of light and sparkles away. Teleporting in plays the same frames backwards.
    """
    c = Canvas(HW, HH)
    hero_figure(c, pal)
    c.outline()
    solid = [(x, y) for y in range(HH) for x in range(HW) if c.px[y][x][3] > 0]
    left, right = min(x for x, _ in solid), max(x for x, _ in solid)
    top = min(y for _, y in solid)
    middle = (left + right) // 2
    if t <= 2:
        amount = [0.35, 0.65, 0.9][t]
        out = Canvas(HW, HH)
        for x, y in solid:
            r, g, b, a = c.px[y][x]
            colour = (round(r + (WARP[0] - r) * amount), round(g + (WARP[1] - g) * amount), round(b + (WARP[2] - b) * amount), a)
            if t >= 1 and y % (3 if t == 1 else 2) == 0:
                continue  # scanlines open up
            shift = 0 if t == 0 else (t if y % 4 < 2 else -t)  # and the rows slide apart
            out.set(x + shift, y, colour)
        if t == 2:
            out.fade(200)
        particles(out, t + 11, 3 + t * 2, [WARP_CORE, WARP], (left - 4, top, right - left + 8, HH - top))
        return out
    # the beam: narrower and fainter, with the sparkles drifting up and out
    width = 6 if t == 3 else 2
    c = Canvas(HW, HH)
    c.rect(middle - width // 2, top - 2, width, HH - top + 2, WARP)
    c.rect(middle - max(1, width // 4), top - 2, max(1, width // 2), HH - top + 2, WARP_CORE)
    particles(c, t + 11, 10, [WARP_CORE, WARP], (left - 6, top - 4 - (t - 3) * 4, right - left + 12, HH - top - 6))
    c.fade(220 if t == 3 else 130)
    return c


HERO_ACTIONS = [
    # (action, seconds per frame, loops)
    ("idle", 0.2, True), ("run", 0.08, True), ("jump", 0.06, False), ("fall", 0.1, True), ("duck", 0.035, False),
    ("climb", 0.12, True), ("slash", 0.036, False), ("hurt", 0.06, False), ("die", 0.12, False), ("gun", 0.05, False),
    ("warpin", 0.1, False), ("warpout", 0.1, False),
]


MONSTERS = {
    # name: (draw function, [(action, seconds per frame, loops)])
    "turret": (turret, [("idle", 0.14, True), ("shoot", 0.08, False), ("hurt", 0.05, False), ("die", 0.1, False)]),
    "walker": (walker, [("walk", 0.1, True), ("fall", 0.08, True), ("hurt", 0.05, False), ("die", 0.1, False)]),
    "patroller": (patroller, [("hop", 0.075, False), ("turn", 0.13, False), ("hurt", 0.05, False), ("die", 0.1, False)]),
    "drone": (drone, [("fly", 0.06, True), ("shoot", 0.08, False), ("hurt", 0.05, False), ("die", 0.1, False)]),
}


def icon():
    """The game's icon (shown in discover): player 1 mid-slash, twice as big, on the night sky of the menus."""
    size, floor = 80, 72  # the canvas, and the top of the ground
    c = Canvas(size, size)
    sky, ground, edge = (16, 20, 44, 255), (72, 80, 96, 255), (40, 46, 60, 255)
    for y in range(size):
        for x in range(size):
            # rounded corners, radius 10
            cx, cy = min(x, size - 1 - x), min(y, size - 1 - y)
            if cx < 10 and cy < 10 and (10 - cx) ** 2 + (10 - cy) ** 2 > 100:
                continue
            c.set(x, y, sky if y < floor else edge if y < floor + 2 else ground)
    for x, y in ((8, 10), (22, 6), (62, 8), (71, 22), (12, 30), (47, 15), (34, 4)):
        c.set(x, y, WHITE)
    for x in range(5, size - 5, 9):
        c.rect(x, floor + 4, 6, 1, edge)
    frame = hero(palette(PLAYER_COLORS[0]), "slash", 2)
    solid = [(x, y) for y in range(frame.h) for x in range(frame.w) if frame.px[y][x][3] > 0]
    left, top = min(x for x, _ in solid), min(y for _, y in solid)
    right, bottom = max(x for x, _ in solid), max(y for _, y in solid)
    ox, oy = size // 2 - (right - left + 1), floor - 2 * (bottom - top + 1)  # centred, feet on the ground
    for x, y in solid:
        c.rect(ox + 2 * (x - left), oy + 2 * (y - top), 2, 2, frame.px[y][x])
    c.save_png(os.path.join(ASSETS, "icon.png"), scale=2)
    print("wrote assets/icon.png")


def main():
    os.makedirs(OUT, exist_ok=True)
    icon()
    preview_path = sys.argv[sys.argv.index("--preview") + 1] if "--preview" in sys.argv else None
    sheets = []
    for name, (draw, actions) in MONSTERS.items():
        sheet = Canvas(CELL * FRAMES, CELL * len(actions))
        animations = {}
        for row, (action, frame_time, loop) in enumerate(actions):
            for t in range(FRAMES):
                sheet.paste(draw(action, t), t * CELL, row * CELL)
            animations[action] = {"frames": [row * FRAMES + t for t in range(FRAMES)], "frameTime": frame_time, "loop": loop}
        sheet.save_png(os.path.join(OUT, f"{name}.png"))
        with open(os.path.join(OUT, f"{name}.json"), "w") as f:
            f.write(f"// {name}: {CELL}x{CELL} frames, one row per action, made by tools/make-sprites.py\n")
            json.dump({"cell": [CELL, CELL], "animations": animations}, f, indent=2)
            f.write("\n")
        sheets.append(sheet)
        print(f"wrote assets/monsters/{name}.png and .json ({', '.join(a for a, _, _ in actions)})")
    os.makedirs(HERO_OUT, exist_ok=True)
    animations = {}
    for i, color in enumerate(PLAYER_COLORS):
        pal = palette(color)
        sheet = Canvas(HW * FRAMES, HH * len(HERO_ACTIONS))
        for row, (action, frame_time, loop) in enumerate(HERO_ACTIONS):
            for t in range(FRAMES):
                sheet.paste(hero(pal, action, t), t * HW, row * HH)
            animations[action] = {"frames": [row * FRAMES + t for t in range(FRAMES)], "frameTime": frame_time, "loop": loop}
        sheet.save_png(os.path.join(HERO_OUT, f"p{i + 1}.png"))
        if i == 0:
            sheets.append(sheet)
    with open(os.path.join(HERO_OUT, "hero.json"), "w") as f:
        f.write(f"// players: {HW}x{HH} frames, one row per action; p1.png ... p8.png share this. Made by tools/make-sprites.py\n")
        json.dump({"cell": [HW, HH], "animations": animations}, f, indent=2)
        f.write("\n")
    print(f"wrote assets/hero/p1.png ... p{len(PLAYER_COLORS)}.png and hero.json ({', '.join(a for a, _, _ in HERO_ACTIONS)})")
    if preview_path:
        # every monster sheet and player 1's sheet side by side on a grey board, big enough to inspect
        gap = 4
        board = Canvas(sum(s.w for s in sheets) + gap * (len(sheets) + 1), max(s.h for s in sheets) + gap * 2)
        board.rect(0, 0, board.w, board.h, (70, 80, 96, 255))
        x = gap
        for s in sheets:
            board.paste(s, x, gap)
            x += s.w + gap
        board.save_png(preview_path, scale=4)
        print("wrote preview", preview_path)


if __name__ == "__main__":
    main()
