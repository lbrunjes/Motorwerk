#!/usr/bin/env python3
"""Draws the Motorwerk logo (a gold gear with an M) and writes icon/motorwerk.png + .ico.
Run from the repo root: python3 scripts/make-icon.py   (needs Pillow)"""
import math
from PIL import Image, ImageDraw

S = 1024  # draw big, scale down for smooth edges
NAVY, GOLD, WHITE = (20, 33, 61, 255), (255, 190, 40, 255), (255, 255, 255, 255)

img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle([24, 24, S - 24, S - 24], radius=200, fill=NAVY)

# Gear: a disc plus 10 trapezoid teeth.
cx = cy = S / 2
r_body, r_tip, teeth = 300, 400, 10
d.ellipse([cx - r_body, cy - r_body, cx + r_body, cy + r_body], fill=GOLD)
for i in range(teeth):
    a = 2 * math.pi * i / teeth
    half_base, half_tip = math.pi / teeth * 0.55, math.pi / teeth * 0.38
    pts = [(cx + r * math.cos(a + o), cy + r * math.sin(a + o))
           for r, o in [(r_body - 10, -half_base), (r_tip, -half_tip), (r_tip, half_tip), (r_body - 10, half_base)]]
    d.polygon(pts, fill=GOLD)
d.ellipse([cx - 215, cy - 215, cx + 215, cy + 215], fill=NAVY)

# A chunky M in the middle.
w, h, t = 300, 250, 70  # width, height, stroke
x0, y0 = cx - w / 2, cy - h / 2
d.polygon([
    (x0, y0 + h), (x0, y0), (x0 + t, y0), (cx, y0 + h * 0.55), (x0 + w - t, y0), (x0 + w, y0),
    (x0 + w, y0 + h), (x0 + w - t, y0 + h), (x0 + w - t, y0 + h * 0.38), (cx, y0 + h * 0.86),
    (x0 + t, y0 + h * 0.38), (x0 + t, y0 + h),
], fill=WHITE)

icon = img.resize((256, 256), Image.LANCZOS)
icon.save("motorwerk/icon/motorwerk.png")
icon.save("motorwerk/icon/motorwerk.ico", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
print("wrote motorwerk/icon/motorwerk.png and .ico")
