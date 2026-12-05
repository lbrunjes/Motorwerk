#!/usr/bin/env python3
"""Draws the controller button icons (Xbox layout) into motorwerk/assets/pad/buttons.png.
A grid of 64x64 cells, 7 across, in the order Icons.FrameOf (motorwerk/UI/Icons.cs) expects:
  0-14  PadButton order: A, B, X, Y, Back, Guide, Start, L-stick click, R-stick click, LB, RB,
        D-pad up, down, left, right
  15-22 sticks pushed: L left, L right, L up, L down, R left, R right, R up, R down
  23-24 LT, RT
  25-27 the whole D-pad, the whole left stick, the whole right stick
Run from the repo root: python3 scripts/make-pad-icons.py   (needs Pillow and the DejaVu fonts)"""
from PIL import Image, ImageDraw, ImageFont

CELL, SCALE, COLS = 64, 4, 7  # draw each cell 4x bigger, then scale down for smooth edges
C = CELL * SCALE
FONT = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", int(C * 0.42))
SMALL = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", int(C * 0.30))
EDGE, BODY, DIM, LIGHT, WHITE = (17, 20, 26), (52, 57, 70), (88, 94, 110), (235, 235, 235), (255, 255, 255)
RIM = (205, 210, 220)  # outer outline: shows on dark and light backgrounds
FACES = [("A", (60, 180, 75)), ("B", (220, 60, 50)), ("X", (40, 120, 220)), ("Y", (240, 190, 30))]
M = C * 0.06  # margin inside the cell
W = int(C * 0.05)  # outline width


def text(d, xy, s, font=FONT, fill=WHITE):
    d.text(xy, s, font=font, fill=fill, anchor="mm")


def disc(d, fill):
    d.ellipse([M, M, C - M, C - M], fill=fill, outline=RIM, width=W)


def face(d, letter, colour):
    disc(d, colour)
    text(d, (C / 2, C / 2 + C * 0.02), letter, fill=EDGE if letter == "Y" else WHITE)


def back(d):  # two overlapping windows
    disc(d, BODY)
    for dx in (-0.07, 0.07):
        x, y = C / 2 + C * dx, C / 2 - C * dx
        d.rectangle([x - C * 0.14, y - C * 0.10, x + C * 0.14, y + C * 0.10], fill=BODY, outline=LIGHT, width=W)


def guide(d):  # a ring with a dot
    disc(d, BODY)
    d.ellipse([C * 0.28, C * 0.28, C * 0.72, C * 0.72], outline=LIGHT, width=W * 2)
    d.ellipse([C * 0.44, C * 0.44, C * 0.56, C * 0.56], fill=LIGHT)


def start(d):  # three lines
    disc(d, BODY)
    for dy in (-0.13, 0, 0.13):
        y = C / 2 + C * dy
        d.rounded_rectangle([C * 0.30, y - W, C * 0.70, y + W], radius=W, fill=LIGHT)


def triangle(d, cx, cy, size, direction, fill, outline=None):
    dx, dy = {"up": (0, -1), "down": (0, 1), "left": (-1, 0), "right": (1, 0)}[direction]
    tip = (cx + dx * size, cy + dy * size)
    side = (-dy * size * 0.9, dx * size * 0.9)
    base = (cx - dx * size * 0.4, cy - dy * size * 0.4)
    d.polygon([tip, (base[0] + side[0], base[1] + side[1]), (base[0] - side[0], base[1] - side[1])],
              fill=fill, outline=outline, width=W // 2 if outline else 0)


def stick(d, letter, arrow=None, click=False, all_ways=False):
    r = C * 0.24  # the stick's cap, with room around it for arrows
    d.ellipse([C / 2 - r, C / 2 - r, C / 2 + r, C / 2 + r], fill=BODY, outline=RIM, width=W)
    d.ellipse([C / 2 - r * 0.72, C / 2 - r * 0.72, C / 2 + r * 0.72, C / 2 + r * 0.72], outline=DIM, width=W)
    text(d, (C / 2, C / 2 + C * 0.01), letter, font=SMALL)
    ways = ["up", "down", "left", "right"] if all_ways else [arrow] if arrow else []
    offsets = {"up": (0, -1), "down": (0, 1), "left": (-1, 0), "right": (1, 0)}
    size = C * 0.17 if arrow else C * 0.10
    for way in ways:
        ox, oy = offsets[way]
        at = C / 2 - M * 0.5 - size  # the arrow's tip just inside the cell
        triangle(d, C / 2 + ox * at, C / 2 + oy * at, size, way, WHITE if arrow else BODY, EDGE)
    if click:  # a press: a ring around the cap
        d.ellipse([M - W, M - W, C - M + W, C - M + W], outline=EDGE, width=W)
        d.ellipse([M, M, C - M, C - M], outline=WHITE, width=W * 2)
        d.ellipse([M + W * 2, M + W * 2, C - M - W * 2, C - M - W * 2], outline=EDGE, width=W)


def bumper(d, label):
    d.rounded_rectangle([M, C * 0.24, C - M, C * 0.76], radius=C * 0.18, fill=BODY, outline=RIM, width=W)
    text(d, (C / 2, C / 2 + C * 0.01), label, font=SMALL)


def trigger(d, label):
    d.rounded_rectangle([C * 0.20, M, C * 0.80, C - M], radius=C * 0.26, fill=BODY, outline=RIM, width=W,
                        corners=(True, True, False, False))
    text(d, (C / 2, C / 2 + C * 0.04), label, font=SMALL)


def dpad(d, lit=None):
    a, b = C * 0.36, C * 0.64  # the cross's arm width
    arms = {"up": [a, M, b, a], "down": [a, b, b, C - M], "left": [M, a, a, b], "right": [b, a, C - M, b]}
    for rim, grow in ((RIM, W), (EDGE, 0)):  # a light rim, then the dark cross inside it
        d.rounded_rectangle([a - grow, M - grow, b + grow, C - M + grow], radius=C * 0.05, fill=rim)
        d.rounded_rectangle([M - grow, a - grow, C - M + grow, b + grow], radius=C * 0.05, fill=rim)
    inset = W
    for way, (x0, y0, x1, y1) in arms.items():
        d.rectangle([x0 + inset, y0 + inset, x1 - inset, y1 - inset], fill=LIGHT if way == lit else BODY)
        cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
        triangle(d, cx, cy, C * 0.06, way, EDGE if way == lit else DIM)
    d.rectangle([a + inset, a + inset, b - inset, b - inset], fill=BODY)


icons = [lambda d, f=f: face(d, *f) for f in FACES] + [
    back, guide, start,
    lambda d: stick(d, "L", click=True), lambda d: stick(d, "R", click=True),
    lambda d: bumper(d, "LB"), lambda d: bumper(d, "RB"),
    lambda d: dpad(d, "up"), lambda d: dpad(d, "down"), lambda d: dpad(d, "left"), lambda d: dpad(d, "right"),
] + [lambda d, s=s, w=w: stick(d, s, arrow=w) for s in "LR" for w in ("left", "right", "up", "down")] + [
    lambda d: trigger(d, "LT"), lambda d: trigger(d, "RT"),
    lambda d: dpad(d), lambda d: stick(d, "L", all_ways=True), lambda d: stick(d, "R", all_ways=True),
]

rows = (len(icons) + COLS - 1) // COLS
sheet = Image.new("RGBA", (COLS * CELL, rows * CELL), (0, 0, 0, 0))
for i, draw in enumerate(icons):
    cell = Image.new("RGBA", (C, C), (0, 0, 0, 0))
    draw(ImageDraw.Draw(cell))
    sheet.paste(cell.resize((CELL, CELL), Image.LANCZOS), ((i % COLS) * CELL, (i // COLS) * CELL))
sheet.save("motorwerk/assets/pad/buttons.png")
print(f"wrote motorwerk/assets/pad/buttons.png ({len(icons)} icons)")
