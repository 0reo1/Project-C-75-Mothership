"""Draws the icons of the orders wheel: src/wheel.png, a row of six 128 px tiles, white on nothing (the game colours them), in the thin lines of the
game's own radial menu. In order: attack, escort, hold, come home, hunt, choose.

  python tools/wheel_icons.py [preview.png]
"""
import math, sys
from pathlib import Path
from PIL import Image, ImageDraw

N, K = 128, 8                       # size of a tile; drawn that much larger, then made small
W = 5.0                             # width of a line


def tile(draw):
    im = Image.new("L", (N * K, N * K), 0); d = ImageDraw.Draw(im)
    def P(p): return (p[0] * K, p[1] * K)
    def line(*pts, w=W):
        d.line([P(p) for p in pts], fill=255, width=round(w * K), joint="curve")
        for p in pts: d.ellipse([(p[0] - w / 2) * K, (p[1] - w / 2) * K, (p[0] + w / 2) * K, (p[1] + w / 2) * K], fill=255)
    def arc(c, r, a, b, w=W): line(*[(c[0] + r * math.cos(math.radians(a + (b - a) * i / 90)), c[1] + r * math.sin(math.radians(a + (b - a) * i / 90))) for i in range(91)], w=w)
    def fill(*pts): d.polygon([P(p) for p in pts], fill=255)
    def dot(c, r): d.ellipse([(c[0] - r) * K, (c[1] - r) * K, (c[0] + r) * K, (c[1] + r) * K], fill=255)
    draw(line, arc, fill, dot); return im.resize((N, N), Image.LANCZOS)


def attack(line, arc, fill, dot):
    arc((64, 64), 34, 0, 360)
    for a in (0, 90, 180, 270): c, s = math.cos(math.radians(a)), math.sin(math.radians(a)); line((64 + 24 * c, 64 + 24 * s), (64 + 50 * c, 64 + 50 * s))
    dot((64, 64), 5)


def escort(line, arc, fill, dot):
    line((64, 16), (102, 29), (100, 66), (88, 90), (64, 110), (40, 90), (28, 66), (26, 29), (64, 16))
    line((44, 72), (64, 50), (84, 72))


def hold(line, arc, fill, dot):
    arc((64, 64), 40, -60, 230)
    a = math.radians(-60); x, y = 64 + 40 * math.cos(a), 64 + 40 * math.sin(a)
    fill((x - 19, y - 9), (x + 7, y - 13), (x + 1, y + 14)); dot((64, 64), 6)


def home(line, arc, fill, dot):
    line((22, 62), (22, 106), (106, 106), (106, 62)); line((64, 18), (64, 70)); fill((43, 62), (85, 62), (64, 88))


def hunt(line, arc, fill, dot):
    arc((64, 64), 46, 0, 360); arc((64, 64), 23, 0, 360, w=3.5); line((64, 64), (64 + 46 * math.cos(math.radians(-50)), 64 + 46 * math.sin(math.radians(-50)))); dot((38, 52), 6); dot((80, 88), 6)


def choose(line, arc, fill, dot):
    for y in (32, 64, 96): line((52, y), (106, y))
    fill((20, 48), (42, 64), (20, 80))


tiles = [tile(f) for f in (attack, escort, hold, home, hunt, choose)]
row = Image.new("RGBA", (N * len(tiles), N), (255, 255, 255, 0))
for i, t in enumerate(tiles): c = Image.new("RGBA", (N, N), (255, 255, 255, 255)); c.putalpha(t); row.paste(c, (i * N, 0))
row.save(Path(__file__).resolve().parent.parent / "src" / "wheel.png", optimize=True)
if len(sys.argv) > 1:
    p = Image.new("RGBA", row.size, (60, 66, 74, 255)); p.alpha_composite(row); small = row.resize((66 * len(tiles), 66), Image.LANCZOS); q = Image.new("RGBA", small.size, (60, 66, 74, 255)); q.alpha_composite(small)
    out = Image.new("RGB", (row.width, N + 80), (60, 66, 74)); out.paste(p.convert("RGB"), (0, 0)); out.paste(q.convert("RGB"), (0, N + 10)); out.save(sys.argv[1])
