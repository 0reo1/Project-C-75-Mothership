"""The arrestor arm's texture. arm_model.py calls dress(): it puts every cut-out of the model on one picture, paints it, writes

  src/arm_base.jpg      colour
  src/arm_normal.jpg    normal x, y, and ambient occlusion
  src/arm_surface.jpg   metal, smoothness

and gives the model back with its texture coordinates. The drone's skin on the grab point keeps the drone's own texture.

The colours are measured from what the arm is seen with, the C-75's cargo hold, its ramp and its landing gear: painted parts are
the warm grey of the hold's frames and panels (112, 112, 104, lit from inside there; a little lighter here), bare ones the bright
steel of its struts. Where things rub the paint is gone, with a rim of green primer round it; grease and dust sit where no
one gets to with a cloth. How deep in a corner a spot is, is worked out from the model itself.
"""
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

SIZE, GUTTER = 2048, 3
# pixels per metre, as they relate to each other: more for what is looked at from close by
FINE = dict(beam=230, pod_beam=230, boom=330, stage=330, wrist=430, head=1000, jaw=1000, jack=1000, jackrod=1000, barrel=330, rod=330, grab_fairing=700, grab_door_l=700, grab_door_r=700, grab_mast=850)
PAINT, STEEL, CHROME, RUBBER, BRONZE, WHITE, SKIN, BLACK = range(8)


# ---------- where everything is ----------

def loose(T, M, unit, flat, cut):
    """Faces that weren't made as a solid: those of a material that look the same way are cut out together, seen square on."""
    for f in range(len(T)):
        if flat[f] is None and M[f] != SKIN:
            k = int(np.argmax(np.abs(unit[f]))); flat[f] = np.delete(T[f], k, 1)[:, ::-1]; cut[f] = f"loose{M[f]}{'xyz'[k]}{unit[f, k] > 0}"


def pack(boxes, scale):
    """Skyline packing: (name, width, height in metres, pixels per metre) -> {name: (x, y, turned, pixels per metre)}, or None."""
    items = []
    for name, w, h, fine in boxes:
        s = fine * scale; pw, ph = int(np.ceil(w * s)) + 2 * GUTTER + 1, int(np.ceil(h * s)) + 2 * GUTTER + 1; turned = ph > pw; items.append((name, max(pw, ph), min(pw, ph), turned, s))
    items.sort(key=lambda t: (-t[2], -t[1])); line = [(0, 0, SIZE)]; out = {}                # the skyline: x, y, width
    for name, w, h, turned, s in items:
        best = None
        for i, (x, y, _) in enumerate(line):
            if x + w > SIZE: break
            top, k, left = y, i, w
            while left > 0: top = max(top, line[k][1]); left -= line[k][2]; k += 1
            if top + h <= SIZE and (best is None or (top, x) < best[:2]): best = (top, x)
        if best is None: return None
        y, x = best; out[name] = (x, y, turned, s); new = []
        for a, b, c in line:
            if a < x: new.append((a, b, min(c, x - a)))
            if a + c > x + w: s0 = max(a, x + w); new.append((s0, b, a + c - s0))
        line = sorted(new + [(x, y + h, w)]); merged = [line[0]]
        for a, b, c in line[1:]:
            if merged[-1][1] == b and merged[-1][0] + merged[-1][2] == a: merged[-1] = (merged[-1][0], b, merged[-1][2] + c)
            else: merged.append((a, b, c))
        line = merged
    return out


# ---------- sums ----------

def smooth(t): t = np.clip(t, 0, 1); return t * t * (3 - 2 * t)


def n3(P, per_metre, seed):
    """Smooth noise 0..1 in space, so that no seam shows between cut-outs. per_metre: patches a metre, one number or one for each direction."""
    Q = (P * np.asarray(per_metre, np.float32) + seed * 17.31).astype(np.float32); i = np.floor(Q).astype(np.int64); f = Q - i; f = f * f * (3 - 2 * f); out = np.zeros(len(P), np.float32)
    for k in range(8):
        d = np.array([k & 1, k >> 1 & 1, k >> 2 & 1]); c = (i + d).astype(np.uint64); h = (c[:, 0] * np.uint64(73856093)) ^ (c[:, 1] * np.uint64(19349663)) ^ (c[:, 2] * np.uint64(83492791)) ^ np.uint64(seed * 2654435)
        h = (h ^ (h >> np.uint64(13))) * np.uint64(1274126177); h = (h ^ (h >> np.uint64(16))) & np.uint64(65535); w = np.where(d, f, 1 - f).prod(1); out += w * (h.astype(np.float32) / 65535)
    return out


def sphere(n):
    k = np.arange(n) + .5; y = 1 - 2 * k / n; a = np.pi * (1 + 5 ** .5) * k; r = np.sqrt(1 - y * y); return np.stack([np.cos(a) * r, y, np.sin(a) * r], 1)


def shade(P, N, T, rng, rays=64):
    """How much of the sky each point sees past the piece itself: the piece is looked at from all round, what isn't in sight from there is in shadow."""
    area = np.linalg.norm(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), axis=1) / 2; step = max(np.sqrt(area.sum() / 700000), .0009); count = np.maximum((area / step ** 2 * 2.5).astype(int), 3)
    i = np.repeat(np.arange(len(T)), count); a, b = rng.random(len(i)), rng.random(len(i)); s = np.sqrt(a); S = (T[i, 0] * (1 - s)[:, None] + T[i, 1] * (s * (1 - b))[:, None] + T[i, 2] * (s * b)[:, None]).astype(np.float32)
    seen, all_ = np.zeros(len(P), np.float32), np.zeros(len(P), np.float32); cell = step * 1.25; Q = (P + N * cell * 1.2).astype(np.float32)
    for d in sphere(rays).astype(np.float32):
        u = np.cross(d, [0, 1, 0] if abs(d[1]) < .9 else [1, 0, 0]).astype(np.float32); u /= np.linalg.norm(u); v = np.cross(d, u); face = np.where(N @ d > .02)[0]
        if len(face) == 0: continue
        x, y, z = S @ u, S @ v, S @ d; x0, y0 = x.min(), y.min(); w = int((x.max() - x0) / cell) + 3; h = int((y.max() - y0) / cell) + 3; at = ((y - y0) / cell).astype(int) * w + ((x - x0) / cell).astype(int); top = np.full(w * h, -9e9, np.float32); o = np.argsort(z); top[at[o]] = z[o]
        q = Q[face]; k = np.clip(((q @ v - y0) / cell).astype(int), 0, h - 1) * w + np.clip(((q @ u - x0) / cell).astype(int), 0, w - 1); c = N[face] @ d; all_[face] += c; seen[face] += c * (q @ d > top[k] - 1.6 * cell)
    return seen / np.maximum(all_, 1e-6)


def nearest(seed, cut, reach):
    """Distance (pixels) to the nearest marked pixel of the same cut-out, up to `reach`."""
    y, x = np.where(seed); at = np.full((SIZE, SIZE, 2), -30000, np.int16); at[y, x] = np.stack([y, x], 1); Y, X = np.mgrid[0:SIZE, 0:SIZE].astype(np.int16); far = np.where(seed, 0, 1e9).astype(np.float32); s = 1
    while s * 2 <= reach: s *= 2
    while s >= 1:
        for dy in (-s, 0, s):
            for dx in (-s, 0, s):
                if dy == dx == 0: continue
                q = np.roll(at, (dy, dx), (0, 1)); c = np.roll(cut, (dy, dx), (0, 1)); d = np.hypot((q[..., 0] - Y).astype(np.float32), (q[..., 1] - X).astype(np.float32)); k = (d < far) & (c == cut) & (q[..., 0] >= 0); far[k] = d[k]; at[k] = q[k]
        s //= 2
    return np.minimum(far, reach)


def letters(text, height, per_metre, font="arialbd.ttf"):
    """A stencil as a picture, its capitals `height` metres high; first row at the top."""
    try: f = ImageFont.truetype(font, 80)
    except OSError: f = ImageFont.load_default(80)
    b = ImageDraw.Draw(Image.new("L", (4, 4))).textbbox((0, 0), text, font=f); im = Image.new("L", (b[2] - b[0] + 8, b[3] - b[1] + 8)); ImageDraw.Draw(im).text((4 - b[0], 4 - b[1]), text, 255, font=f)
    k = height * per_metre / (b[3] - b[1]); return np.asarray(im.resize((max(int(im.width * k), 1), max(int(im.height * k), 1)), Image.LANCZOS), np.float32) / 255


# ---------- the paint ----------

class Skin:
    def __init__(self, made, finished):
        self.names = list(made); self.flats, self.cuts, boxes, low = {}, {}, {}, {}
        for n, p in made.items():
            T, M, N, unit = finished[n]; flat, cut = list(p.flat), list(p.cut); loose(T, M, unit, flat, cut); self.flats[n], self.cuts[n] = flat, cut
            for f, c, m in zip(flat, cut, M):
                if m == SKIN: continue
                k = c if c.startswith(("bolt", "washer")) else f"{n}/{c}"; lo, hi, fine = boxes.get(k, (np.full(2, 9e9), np.full(2, -9e9), 0)); boxes[k] = (np.minimum(lo, f.min(0)), np.maximum(hi, f.max(0)), max(fine, min(FINE[n], 600) if "/" not in k else FINE[n]))
        a, b = .3, 1.6
        for _ in range(12):
            m = (a + b) / 2; got = pack([(k, *(h - l), f) for k, (l, h, f) in boxes.items()], m)
            if got: a, self.place = m, got
            else: b = m
        self.scale, self.boxes = a, boxes; self.ids = {k: i for i, k in enumerate(boxes)}
        self.rng = np.random.default_rng(3); s = (SIZE, SIZE); self.cut = np.full(s, -1, np.int32); self.piece = np.full(s, -1, np.int8); self.mat = np.full(s, -1, np.int8); self.pos = np.zeros((*s, 3), np.float32); self.nrm = np.zeros((*s, 3), np.float32); self.per = np.ones(s, np.float32); self.up = np.zeros(s, np.float32)
        self.at, self.sharp, self.dent = {}, np.zeros(s, bool), np.zeros(s, bool); self.core = np.zeros(s, bool)
        for i, n in enumerate(self.names): self.lay(i, n, finished[n])

    def key(self, n, c): return c if c.startswith(("bolt", "washer")) else f"{n}/{c}"

    def lay(self, i, n, finished):
        """Every triangle's corners on the picture (pixels), and what of the model is at each pixel."""
        T, M, N, unit = finished; at = np.zeros((len(T), 3, 2)); done = set()
        for f in range(len(T)):
            if M[f] == SKIN: continue
            k = self.key(n, self.cuts[n][f]); x, y, turned, s = self.place[k]; q = (self.flats[n][f] - self.boxes[k][0]) * s; at[f] = (q[:, ::-1] if turned else q) + [x + GUTTER + .5, y + GUTTER + .5]
        self.at[n] = at / SIZE; mine = [f for f in range(len(T)) if M[f] != SKIN]; first = {}
        for f in mine:                                                                       # cut-outs shared by many are painted for the first of them
            k = self.key(n, self.cuts[n][f])
            if "/" in k: continue
            c = tuple(np.round(at[f].ravel(), 2))
            if (k, c) in first: done.add(f)
            else: first[(k, c)] = f
        for grow in (0., 2.5):
            for f in mine:
                if f in done: continue
                k = self.key(n, self.cuts[n][f]); a = at[f]; lo = np.maximum(np.floor(a.min(0) - grow).astype(int), 0); hi = np.minimum(np.ceil(a.max(0) + grow).astype(int) + 1, SIZE); X, Y = np.meshgrid(np.arange(lo[0], hi[0]) + .5, np.arange(lo[1], hi[1]) + .5)
                d = (a[1, 0] - a[0, 0]) * (a[2, 1] - a[0, 1]) - (a[2, 0] - a[0, 0]) * (a[1, 1] - a[0, 1])
                if abs(d) < 1e-7: continue
                w1 = ((X - a[0, 0]) * (a[2, 1] - a[0, 1]) - (a[2, 0] - a[0, 0]) * (Y - a[0, 1])) / d; w2 = ((a[1, 0] - a[0, 0]) * (Y - a[0, 1]) - (X - a[0, 0]) * (a[1, 1] - a[0, 1])) / d; w0 = 1 - w1 - w2
                e = [(grow + .5) * np.linalg.norm(a[(j + 2) % 3] - a[(j + 1) % 3]) / abs(d) for j in range(3)]; s = np.s_[lo[1]:hi[1], lo[0]:hi[0]]; m = (w0 >= -e[0]) & (w1 >= -e[1]) & (w2 >= -e[2]) & (self.cut[s] < 0) if grow else (w0 >= -1e-6) & (w1 >= -1e-6) & (w2 >= -1e-6)
                if grow: w = np.clip(np.stack([w0, w1, w2], -1)[m], -.3, 1.3); w /= w.sum(1)[:, None]
                else: w = np.stack([w0, w1, w2], -1)[m]; self.core[s] |= m
                if not m.any(): continue
                self.pos[s][m] = w @ T[f]; self.nrm[s][m] = w @ N[f]; self.cut[s][m] = self.ids[k]; self.piece[s][m] = i; self.mat[s][m] = M[f]; self.per[s][m] = self.place[k][3]; q = self.flats[n][f] - self.boxes[k][0]; self.up[s][m] = w @ q[:, 1]
        # edges: which stand out (they get worn), which are corners between two faces (they get dirty)
        c = np.round(T * 1e5).astype(np.int64); edges = {}
        for f in mine:
            for j in range(3): p, q = tuple(c[f, j]), tuple(c[f, (j + 1) % 3]); edges.setdefault((min(p, q), max(p, q)), []).append((f, j))
        for e in edges.values():
            if len(e) != 2: continue
            (f, i0), (g, j0) = e; cos = unit[f] @ unit[g]
            if cos > .93: continue                                                           # 22 degrees
            out = unit[f] @ (T[g].mean(0) - T[f].mean(0)) < 0; mask = self.sharp if out else self.dent
            for h, j in e:
                a, b = at[h, j], at[h, (j + 1) % 3]; m = max(int(np.linalg.norm(b - a) * 2), 1) + 1; l = np.linspace(0, 1, m)[:, None]; p = np.clip((a + (b - a) * l).astype(int), 0, SIZE - 1); mask[p[:, 1], p[:, 0]] = True

    def paint(self, finished):
        k = np.where(self.cut >= 0); P, N, M, I = self.pos[k], self.nrm[k], self.mat[k], self.piece[k]; N = N / np.maximum(np.linalg.norm(N, axis=1), 1e-9)[:, None]; per = self.per[k]; n = len(P); who = {name: I == i for i, name in enumerate(self.names)}
        worn = nearest(self.sharp & (self.cut >= 0), self.cut, 24)[k] / per; corner = nearest(self.dent & (self.cut >= 0), self.cut, 24)[k] / per; ao = np.ones(n, np.float32)
        shared = np.isin(self.cut[k], [i for name, i in self.ids.items() if "/" not in name])
        def one(name):
            m = np.where(who[name] & ~shared)[0]
            if len(m): ao[m] = shade(P[m], N[m], finished[name][0], np.random.default_rng(self.names.index(name)))
        with ThreadPoolExecutor(6) as ex: list(ex.map(one, self.names))
        ao[shared] = .62 + .38 * smooth(self.up[k][shared] / .008)
        # smoothed a little: it was looked at from a limited number of sides
        img = np.zeros((SIZE, SIZE), np.float32); img[k] = ao; got = (self.cut >= 0)
        for _ in range(2):
            t, w = np.zeros_like(img), np.zeros_like(img)
            for dy in (-1, 0, 1):
                for dx in (-1, 0, 1): same = (np.roll(self.cut, (dy, dx), (0, 1)) == self.cut) & got; t += np.roll(img, (dy, dx), (0, 1)) * same; w += same
            img = t / np.maximum(w, 1)
        ao = img[k]; hollow = np.clip((.80 - ao) / .65, 0, 1) ** 1.2

        cloud = .6 * n3(P, 5, 1) + .4 * n3(P, 17, 2); patch = n3(P, 60, 3); fine = n3(P, 210, 4); grain = n3(P, 620, 5); small = np.isin(I, [self.names.index(x) for x in ("head", "jaw", "jack", "jackrod", "grab_mast", "grab_fairing", "grab_door_l", "grab_door_r")])
        colour = np.zeros((n, 3), np.float32); metal = np.zeros(n, np.float32); gloss = np.full(n, .4, np.float32); high = np.zeros(n, np.float32); rgb = lambda *c: np.array(c, np.float32) / 255
        steel = rgb(128, 129, 131); z = P[:, 2]; r = np.hypot(P[:, 0], P[:, 1]); turn = np.arctan2(P[:, 1], P[:, 0])

        def coat(m, tone, shine, wide, bare=1.):
            """A coat of paint: worn through at the edges, primer round the bare metal."""
            w = np.where(small[m], .0032, wide); e = np.clip(1 - worn[m] / w, 0, 1); p = (.55 * patch[m] + .45 * fine[m] - .5) * 2.4; seat = e > 0
            gone = np.where(seat, e * bare + p - .72, -1.); chip = (n3(P[m], np.where(small[m][0], 95, 34), 8) - .795) * 6 + (fine[m] - .5) * .9 - .10; gone = np.maximum(gone, chip); hole = smooth(gone / .10); primer = smooth((gone + .16) / .10)
            c = tone * (1 + .10 * (cloud[m] - .5) + .05 * (patch[m] - .5) + .035 * (grain[m] - .5))[:, None]; c += (rgb(133, 140, 96) - c) * primer[:, None]; c += (steel * (.92 + .3 * fine[m])[:, None] - c) * hole[:, None]
            colour[m] = c; metal[m] = hole * .92; gloss[m] = shine + .10 * (cloud[m] - .5) + .05 * (fine[m] - .5) + hole * (.52 - shine); high[m] += -.00012 * smooth((gone + .08) / .12) + .00004 * grain[m]

        def bare(m, tone, shine, dull=.0):
            """Bare metal: bright where it is rubbed, dark where it isn't."""
            w = np.where(small[m], .0030, .008); e = np.clip(1 - worn[m] / w, 0, 1); k_ = 1 + .16 * (cloud[m] - .5) + .10 * (fine[m] - .5) + .30 * e * (.4 + .9 * patch[m]) - dull * (1 - e)
            colour[m] = tone * k_[:, None]; metal[m] = .93; gloss[m] = shine + .16 * (cloud[m] - .5) + .08 * (fine[m] - .5) + .14 * e; high[m] += .00005 * grain[m]

        m = np.where(M == PAINT)[0]; coat(m, rgb(143, 143, 134), .41, .009)
        m = np.where(M == WHITE)[0]; coat(m, rgb(206, 205, 196), .44, .007, .9)
        m = np.where(M == BLACK)[0]; coat(m, rgb(38, 38, 39), .42, .007, .9)
        m = np.where(M == STEEL)[0]; bare(m, steel * .93, .47, .10)
        m = np.where(M == BRONZE)[0]; bare(m, rgb(161, 118, 70), .50, .18)
        # ground and polished: scratches along it, as the seals leave them
        m = np.where(M == CHROME)[0]; line = np.maximum(smooth((n3(P[m], (520, 520, 5), 6) - .80) / .1), .7 * smooth((n3(P[m], (260, 260, 11), 7) - .84) / .08)); film = smooth((cloud[m] - .50) / .25)
        colour[m] = rgb(196, 199, 203) * (1 - .10 * line - .05 * film)[:, None]; metal[m] = 1; gloss[m] = .86 - .16 * line - .07 * film
        # hoses and rubber: dull, dusty on top
        m = np.where(M == RUBBER)[0]; dust = smooth((N[m, 1] - .2) / .8) * (.3 + .7 * cloud[m]); colour[m] = rgb(37, 36, 35) * (1 + .25 * (patch[m] - .5))[:, None] + dust[:, None] * rgb(34, 32, 28); gloss[m] = .34 - .14 * dust + .06 * (fine[m] - .5)

        self.marks(P, N, M, who, colour, metal, gloss, high, turn, r, z, patch, fine)

        # dust and grease: in every corner, and run down from the glands
        dirt = np.clip(.95 * hollow * (.55 + .7 * cloud) + .55 * np.clip(1 - corner / np.where(small, .004, .012), 0, 1) * (.35 + .9 * patch), 0, 1); boom = who["boom"]
        dirt = np.maximum(dirt, np.where(boom & (r < .1262) & (z > .4), smooth((z - 2.45) / .45) * (.10 + .6 * n3(P, (38, 38, 2.4), 9)), 0)); dirt = np.where(M == CHROME, dirt * .5, dirt)
        grease = smooth((n3(P, 9, 10) - .45) / .2); tone = rgb(58, 52, 44) * (1 - grease)[:, None] + rgb(30, 26, 22) * grease[:, None]; mix = .78 * dirt; colour += (tone - colour) * mix[:, None]; metal *= 1 - .75 * dirt; gloss += (.22 + .30 * grease - gloss) * dirt
        colour *= (1 - .16 * hollow)[:, None]
        self.result = k, colour, metal, gloss, high, ao; return self

    def marks(self, P, N, M, who, colour, metal, gloss, high, turn, r, z, patch, fine):
        """What is painted and welded on: warning stripes and stencils on the boom, letters on the clamp."""
        rgb = lambda *c: np.array(c, np.float32) / 255; boom = who["boom"] & (M == PAINT); tube = boom & (r > .122) & (r < .1272)
        left = lambda m: metal[m] < .3                                                      # not where the paint is gone
        q = (z + .125 * turn) / (.125 * 2 * np.pi / 7); f = q - np.floor(q); m = tube & (z > 2.36) & (z < 2.59) & left(slice(None)); m = np.where(m)[0]; t = smooth((np.abs(f[m] - .5) - .25) * 30 + .5); yellow, black = rgb(196, 152, 44), rgb(37, 36, 35); base = black + (yellow - black) * t[:, None]; colour[m] = base * (1 + .16 * (patch[m] - .5))[:, None]; gloss[m] = .42
        for a in (2.36, 2.59): m = np.where(tube & (np.abs(z - a) < .004) & left(slice(None)))[0]; colour[m] = black
        for z0 in (.36, 2.86): m = np.where(boom & (np.abs(z - z0) < .013) & (r > .1262))[0]; high[m] += .0007 * np.abs(np.sin(turn[m] * 34 + 6 * patch[m])); colour[m] *= .9          # the welds' ripples

        def stencil(here, s, t, text, height, tone, strength=.85):
            """s: along the line of letters, t: up, both from its middle (m)."""
            im = letters(text, height, 1600); x, y = (s[here] * 1600 + im.shape[1] / 2).astype(int), (im.shape[0] / 2 - t[here] * 1600).astype(int); ok = (x >= 0) & (x < im.shape[1]) & (y >= 0) & (y < im.shape[0]); at = np.where(here)[0][ok]; k = im[y[ok], x[ok]] * strength * (metal[at] < .3) * (.75 + .35 * patch[at]); k = np.clip(k, 0, 1); colour[at] += (tone - colour[at]) * k[:, None]
        # read from the side: on the left the letters run down the arm, on the right up it
        for side in (-1, 1):
            here = tube & (P[:, 0] * side > .02); s = lambda c: (z - c) * side; t = P[:, 1]
            stencil(here, s(1.53), t - .002, "ARRESTOR ARM", .031, rgb(40, 40, 40)); stencil(here, s(2.09), t, "KEEP CLEAR", .038, rgb(150, 34, 28)); stencil(here, s(.64), t + .022, "HYD 3000 PSI", .024, rgb(40, 40, 40)); stencil(here, s(.64), t - .016, "MAX LOAD 6500 KG", .024, rgb(40, 40, 40))
            clamp = who["head"] & (M == PAINT) & (N[:, 0] * side > .9); stencil(clamp, P[:, 2] * side, P[:, 1] - .2055, "C-75", .015, rgb(40, 40, 40)); stencil(clamp, P[:, 2] * side, P[:, 1] - .254, "KEEP HANDS CLEAR", .0058, rgb(150, 34, 28))
            beam = who["beam"] & (M == PAINT) & (N[:, 0] * side > .9) & (np.abs(P[:, 0]) < .03)
            for c in (.82, 2.05): stencil(beam, (z - c) * side, P[:, 1] - 2.94, "C-75 ARR GEAR", .030, rgb(48, 48, 48))
        # wear all round where the jaws' liners and the hooks of the clamp rub: already by their edges

    def pictures(self):
        k, colour, metal, gloss, high, ao = self.result; s = (SIZE, SIZE); H = np.zeros(s, np.float32); H[k] = high; gx, gy = np.zeros(s, np.float32), np.zeros(s, np.float32)
        for ax, g in ((1, gx), (0, gy)):
            a, b = np.roll(H, -1, ax), np.roll(H, 1, ax); sa, sb = np.roll(self.cut, -1, ax) == self.cut, np.roll(self.cut, 1, ax) == self.cut; d = np.where(sa, a, H) - np.where(sb, b, H); g[:] = d / np.maximum(sa.astype(int) + sb, 1)
        g = np.stack([-gx * self.per, -gy * self.per, np.ones(s, np.float32)], -1); g /= np.linalg.norm(g, axis=-1, keepdims=True); shadow = np.ones(s, np.float32); shadow[k] = ao
        base, normal, surface = np.full((*s, 3), .4, np.float32), np.stack([g[..., 0] * .5 + .5, g[..., 1] * .5 + .5, shadow], -1), np.zeros((*s, 3), np.float32); base[k] = np.clip(colour, 0, 1); surface[..., 1] = .4; surface[k] = np.stack([np.clip(metal, 0, 1), np.clip(gloss, .05, .95), np.zeros(len(metal), np.float32)], 1); return base, normal, surface


def dress(made, src):
    import arm_model as A
    finished = {n: A.finish(p) for n, p in made.items()}; skin = Skin(made, finished).paint(finished); base, normal, surface = skin.pictures(); image = lambda a: Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)[::-1])
    for a, n, q in ((base, "arm_base.jpg", 93), (normal, "arm_normal.jpg", 94), (surface, "arm_surface.jpg", 91)): image(a).save(Path(src) / n, quality=q, subsampling=0)
    print(f"arm's texture: {(skin.cut >= 0).mean():.0%} used, scale {skin.scale:.2f} (the clamp has {FINE['head'] * skin.scale:.0f} pixels to the metre, the boom {FINE['boom'] * skin.scale:.0f}); " + ", ".join(f"{n} {(Path(src) / n).stat().st_size // 1024} KB" for n in ("arm_base.jpg", "arm_normal.jpg", "arm_surface.jpg")))
    return {n: A.corners(p, finished[n][0], finished[n][1], finished[n][2], skin.at[n]) for n, p in made.items()}
