"""Draws the stencils on the drones: src/marks.png, 8 x 4 tiles, white on black. The numbers 1 to 19 first, then the classes in the order of
Hammerheads.IndexOf, less the first: the same signs as on the orders wheel (wheel_icons.py), in bolder lines.

  python tools/markings.py [preview.png]
"""
import sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter
import wheel_icons as wheel

N, K = 256, 4                       # size of a tile; drawn that much larger, then made small
# strokes on a grid 4 wide and 7 high, from the top left, corners cut as sign painters cut them; and the bridges that hold a stencil together
C = .9
DIGITS = {
    "0": ([[(0, C), (C, 0), (4 - C, 0), (4, C), (4, 7 - C), (4 - C, 7), (C, 7), (0, 7 - C), (0, C)]], [((2, -1), (2, 1)), ((2, 6), (2, 8))]),
    "1": ([[(.9, 1.5), (2.4, 0), (2.4, 7)], [(.8, 7), (4, 7)]], []),
    "2": ([[(0, 1.6), (0, C), (C, 0), (4 - C, 0), (4, C), (4, 2.6), (0, 6.2), (0, 7), (4, 7)]], [((2, -1), (2, 1))]),
    "3": ([[(0, 1.5), (0, C), (C, 0), (4 - C, 0), (4, C), (4, 2.7), (3.3, 3.4), (4, 4.1), (4, 7 - C), (4 - C, 7), (C, 7), (0, 7 - C), (0, 5.5)], [(1.4, 3.4), (3.3, 3.4)]], [((2, -1), (2, 1)), ((2, 6), (2, 8))]),
    "4": ([[(2.9, 7), (2.9, 0), (0, 4.4), (0, 5), (4.3, 5)]], [((1.9, 4), (1.9, 6))]),
    "5": ([[(4, 0), (0, 0), (0, 3), (4 - C, 3), (4, 3 + C), (4, 7 - C), (4 - C, 7), (C, 7), (0, 7 - C), (0, 5.5)]], [((2, 6), (2, 8))]),
    "6": ([[(4, 1.5), (4, C), (4 - C, 0), (C, 0), (0, C), (0, 7 - C), (C, 7), (4 - C, 7), (4, 7 - C), (4, 3 + C), (4 - C, 3), (0, 3)]], [((2, -1), (2, 1)), ((2, 6), (2, 8))]),
    "7": ([[(0, 0), (4, 0), (4, .8), (1.5, 7)]], [((2, -1), (2, 1))]),
    "8": ([[(C, 0), (4 - C, 0), (4, C), (4, 2.6), (3.3, 3.4), (4, 4.2), (4, 7 - C), (4 - C, 7), (C, 7), (0, 7 - C), (0, 4.2), (.7, 3.4), (0, 2.6), (0, C), (C, 0)], [(.7, 3.4), (3.3, 3.4)]], [((2, -1), (2, 1)), ((2, 6), (2, 8))]),
    "9": ([[(0, 5.5), (0, 7 - C), (C, 7), (4 - C, 7), (4, 7 - C), (4, C), (4 - C, 0), (C, 0), (0, C), (0, 4 - C), (C, 4), (4, 4)]], [((2, -1), (2, 1)), ((2, 6), (2, 8))]),
}


def number(n):
    im = Image.new("L", (N * K, N * K), 0); d = ImageDraw.Draw(im); text = str(n)
    high, wide = .80 * N * K, (.44 if len(text) == 1 else .30) * N * K; w = .125 * N * K if len(text) == 1 else .105 * N * K; gap = .17 * N * K
    left = (N * K - len(text) * wide - (len(text) - 1) * gap) / 2; top = (N * K - high) / 2
    for i, c in enumerate(text):
        lines, bridges = DIGITS[c]
        def at(p, i=i): return left + i * (wide + gap) + p[0] / 4 * wide, top + p[1] / 7 * high
        for l in lines:
            pts = [at(p) for p in l]
            for a, b in zip(pts, pts[1:]): d.line([a, b], fill=255, width=round(w))
            r = w / 2
            for x, y in pts[1:-1] + ([pts[0]] if l[0] == l[-1] else []): d.regular_polygon((x, y, r * 1.08), 8, rotation=22.5, fill=255)
        for a, b in bridges: d.line([at(a), at(b)], fill=0, width=round(.028 * N * K))
    return im.resize((N, N), Image.LANCZOS)


def sign(draw):
    """One of the wheel's in thicker lines, as large as the tile allows: they have different sizes there."""
    def bold(line, arc, fill, dot):
        draw(lambda *p, w=wheel.W: line(*p, w=w * 1.7), lambda c, r, a, b, w=wheel.W: arc(c, r, a, b, w=w * 1.7), fill, lambda c, r: dot(c, r * 1.1))
    im = wheel.tile(bold).resize((3 * N, 3 * N), Image.LANCZOS); im = im.crop(im.point(lambda v: 255 * (v > 20)).getbbox())
    s = .9 * N / max(im.size); im = im.resize((round(im.width * s), round(im.height * s)), Image.LANCZOS)
    out = Image.new("L", (N, N), 0); out.paste(im, ((N - im.width) // 2, (N - im.height) // 2)); return out


def worn(tiles):
    """Sprayed, and flown with since: a soft edge, a little rubbed, a few chips. The same everywhere, so nobody looks at that."""
    rng = np.random.default_rng(75); out = []
    for t in tiles:
        def noise(n, s=0): return np.asarray(Image.fromarray((rng.random((n, n)) * 255).astype("uint8")).resize((N, N), Image.BICUBIC), float) / 255
        a = np.asarray(t.filter(ImageFilter.GaussianBlur(.7)), float) / 255
        rub = .86 + .14 * noise(9) - .16 * np.clip(noise(48) - .62, 0, 1) / .38
        chips = np.clip((noise(80) * .6 + noise(20) * .4 - .79) * 12, 0, 1)
        out.append(Image.fromarray(np.clip(a * rub * (1 - .5 * chips) * 255, 0, 255).astype("uint8")))
    return out


if __name__ == "__main__":
    w = wheel
    tiles = worn([number(n) for n in range(1, 20)] + [sign(f) for f in (w.a2a, w.a2g, w.gunfighter, w.strike, w.jammer, w.guardian, w.hunter, w.ship, w.swarm, w.scout, w.interceptor, w.decoy, w.hive)])
    sheet = Image.new("L", (8 * N, 4 * N), 0)
    for i, t in enumerate(tiles): sheet.paste(t, (i % 8 * N, i // 8 * N))
    sheet.save(Path(__file__).resolve().parent.parent / "src" / "marks.png", optimize=True)
    if len(sys.argv) > 1: ImageChops.composite(Image.new("RGB", sheet.size, (50, 53, 56)), Image.new("RGB", sheet.size, (165, 168, 166)), sheet).save(sys.argv[1])
