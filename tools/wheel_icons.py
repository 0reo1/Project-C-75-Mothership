"""Draws the icons of the orders wheel: src/wheel.png, a row of 128 px tiles, white on nothing (the game colours them), in the thin lines of the
game's own radial menu. In order: attack, escort, hold, come home, hunt, choose; then for the classes: back, A2A, A2G, Gunfighter, Strike, Jammer,
Guardian, Radar Hunter, Ship Killer, Swarm, Scout, Interceptor, Decoy, Hive; and last the order that came later: launch all.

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


def back(line, arc, fill, dot):
    line((104, 64), (28, 64)); line((56, 34), (26, 64), (56, 94))


def a2a(line, arc, fill, dot):                                                  # a missile going up
    line((64, 108), (64, 36)); fill((54, 40), (74, 40), (64, 14)); line((64, 58), (92, 80)); line((64, 58), (36, 80)); line((64, 94), (82, 110)); line((64, 94), (46, 110))


def a2g(line, arc, fill, dot):                                                  # one coming down on the ground
    line((30, 18), (72, 66)); fill((63, 72), (79, 58), (88, 84)); line((44, 34), (44, 60)); line((44, 34), (70, 32)); line((18, 108), (110, 108)); arc((90, 108), 20, 180, 360, w=3.5)


def gunfighter(line, arc, fill, dot):
    for x in (32, 64, 96): line((x - 10, 106), (x - 10, 50), (x, 22), (x + 10, 50), (x + 10, 106), (x - 10, 106), w=4); line((x - 10, 86), (x + 10, 86), w=4)


def strike(line, arc, fill, dot):                                               # a bomb
    line((64, 114), (45, 92), (43, 62), (55, 42), (73, 42), (85, 62), (83, 92), (64, 114)); line((55, 42), (42, 14), (86, 14), (73, 42)); line((64, 14), (64, 40), w=3.5)


def jammer(line, arc, fill, dot):
    dot((64, 52), 7); line((64, 52), (64, 112)); line((46, 112), (82, 112))
    for r in (22, 40): arc((64, 52), r, -48, 48); arc((64, 52), r, 132, 228)


def guardian(line, arc, fill, dot):                                             # the escort's shield, with a bolt on it
    line((64, 14), (104, 28), (102, 66), (90, 92), (64, 114), (38, 92), (26, 66), (24, 28), (64, 14)); fill((74, 32), (45, 68), (62, 68), (54, 98), (84, 58), (67, 58))


def hunter(line, arc, fill, dot):                                               # a radar's dish
    arc((82, 42), 46, 70, 200); line((98, 85), (39, 26), w=4); line((68, 56), (92, 32), w=4); dot((94, 30), 6); line((52, 80), (40, 112)); line((22, 112), (72, 112))


def ship(line, arc, fill, dot):
    line((12, 74), (116, 74), (100, 102), (30, 102), (12, 74)); line((40, 74), (40, 54), (84, 54), (84, 74)); line((60, 54), (60, 24)); line((48, 34), (72, 34), w=3.5); line((84, 62), (104, 58), w=3.5)


def swarm(line, arc, fill, dot):
    for x, y in ((64, 16), (36, 46), (92, 46), (20, 82), (64, 74), (108, 82)): line((x, y), (x + 11, y + 26), (x, y + 19), (x - 11, y + 26), (x, y), w=3.5)


def scout(line, arc, fill, dot):                                                # an eye
    arc((64, 104), 66, -143, -37); arc((64, 24), 66, 37, 143); arc((64, 64), 17, 0, 360); dot((64, 64), 7)


def interceptor(line, arc, fill, dot):                                          # a missile on its way to something far off
    line((16, 112), (62, 66)); fill((54, 60), (68, 74), (80, 48)); line((30, 98), (26, 84), w=4); line((30, 98), (44, 102), w=4)
    arc((94, 34), 20, 0, 360, w=4); dot((94, 34), 5)


def decoy(line, arc, fill, dot):                                                # a big aircraft, which isn't there
    for a, b in (((64, 10), (64, 26)), ((64, 38), (64, 54)), ((64, 66), (64, 82)), ((64, 94), (64, 110)), ((56, 46), (38, 56)), ((28, 62), (10, 72)), ((72, 46), (90, 56)), ((100, 62), (118, 72)), ((54, 104), (40, 112)), ((74, 104), (88, 112))): line(a, b, w=6)


def hive(line, arc, fill, dot):                                                 # a drone, and small ones that swarm out of it
    line((64, 74), (82, 112), (64, 102), (46, 112), (64, 74))
    for x, y in ((64, 14), (30, 30), (98, 30), (14, 66), (114, 66)): fill((x, y - 8), (x + 11, y + 13), (x, y + 7), (x - 11, y + 13))


def launch(line, arc, fill, dot):                                               # "come home" the other way round, and all of them
    line((16, 76), (16, 108), (112, 108), (112, 76))
    for x, y in ((64, 14), (34, 40), (94, 40)): line((x, 90), (x, y + 18)); fill((x - 15, y + 22), (x + 15, y + 22), (x, y))


if __name__ == "__main__":
    tiles = [tile(f) for f in (attack, escort, hold, home, hunt, choose, back, a2a, a2g, gunfighter, strike, jammer, guardian, hunter, ship, swarm, scout, interceptor, decoy, hive, launch)]
    row = Image.new("RGBA", (N * len(tiles), N), (255, 255, 255, 0))
    for i, t in enumerate(tiles): c = Image.new("RGBA", (N, N), (255, 255, 255, 255)); c.putalpha(t); row.paste(c, (i * N, 0))
    row.save(Path(__file__).resolve().parent.parent / "src" / "wheel.png", optimize=True)
    if len(sys.argv) > 1:
        p = Image.new("RGBA", row.size, (60, 66, 74, 255)); p.alpha_composite(row); small = row.resize((66 * len(tiles), 66), Image.LANCZOS); q = Image.new("RGBA", small.size, (60, 66, 74, 255)); q.alpha_composite(small)
        out = Image.new("RGB", (row.width, N + 80), (60, 66, 74)); out.paste(p.convert("RGB"), (0, 0)); out.paste(q.convert("RGB"), (0, N + 10)); out.save(sys.argv[1])
