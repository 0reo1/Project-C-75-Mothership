"""Paints the wing pods' own surface: src/pod_normal.png (normal x, y, and ambient occlusion) and src/pod_surface.jpg (how light the paint is, metal, smoothness).

  python tools/pod_skin.py             writes both
  python tools/pod_skin.py preview d   also writes pictures of them to the folder d

The livery isn't in them: PodPaint.cs unwraps the paint of the Mercator's own engine nacelles onto the pod in the game, whichever
livery it wears, and puts these over it. pod_shape.npz is the pod's skin as it hangs on the wing (metres; hull, left and right door).

The texture is the pod's six sides laid flat, each seen square on, 140 pixels to the metre (the C-75's own skin has 62 to 77). The
layout is in `SIDES`; PodPaint.cs has the same numbers.
"""
import sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

HERE = Path(__file__).resolve().parent
SIZE, SCALE = 2048, 140.
# name: (which way the face looks, texture's right and up as directions, middle in space along those, middle in the texture (pixels), pixels per metre)
SIDES = dict(
    belly=((0, -1, 0), (0, 0, 1), (1, 0, 0), (0., 0.), (900, 290), SCALE),
    left=((-1, 0, 0), (0, 0, 1), (0, 1, 0), (0., -1.30), (900, 798), SCALE),
    right=((1, 0, 0), (0, 0, 1), (0, 1, 0), (0., -1.30), (900, 1242), SCALE),
    top=((0, 1, 0), (0, 0, 1), (1, 0, 0), (0., 0.), (900, 1750), SCALE),
    nose=((0, 0, 1), (0, 1, 0), (1, 0, 0), (-1.30, 0.), (1935, 420), 80.),
    tail=((0, 0, -1), (0, 1, 0), (1, 0, 0), (-1.30, 0.), (1935, 1240), 80.))
NAMES = list(SIDES)


def side_of(n):
    """The side a triangle is on, from its normal. The sloping ends are the nose's and the tail's, the round edges go with the nearer side."""
    n = np.asarray(n); w = np.stack([-n[:, 1], -n[:, 0], n[:, 0], n[:, 1], n[:, 2] * 1.15, -n[:, 2] * 1.15], 1); return w.argmax(1)


def lay(p, side):
    """Pixels (from the lower left) of points p on a side."""
    _, u, v, (cu, cv), (x, y), s = SIDES[side]; p = np.asarray(p, float); return np.stack([x + (p @ np.array(u, float) - cu) * s, y + (p @ np.array(v, float) - cv) * s], -1)


def noise(shape, cells, seed, stretch=(1, 1)):
    r = np.random.default_rng(seed); h, w = shape; ny, nx = max(int(cells / stretch[1]), 2), max(int(cells / stretch[0]), 2); g = r.random((ny + 3, nx + 3)).astype(np.float32)
    y, x = np.linspace(0, ny, h, dtype=np.float32), np.linspace(0, nx, w, dtype=np.float32); yi, xi = y.astype(int), x.astype(int); fy, fx = (y - yi)[:, None], (x - xi)[None]; fy, fx = fy * fy * (3 - 2 * fy), fx * fx * (3 - 2 * fx)
    a = g[yi][:, xi]; b = g[yi][:, xi + 1]; c = g[yi + 1][:, xi]; d = g[yi + 1][:, xi + 1]; return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


def smooth(t): t = np.clip(t, 0, 1); return t * t * (3 - 2 * t)


class Skin:
    def __init__(self):
        d = np.load(HERE / "pod_shape.npz"); self.p, self.n, self.door = d["p"].astype(float), d["n"].astype(float), d["door"]
        f = np.cross(self.p[:, 1] - self.p[:, 0], self.p[:, 2] - self.p[:, 0]); self.fn = f / (np.linalg.norm(f, axis=1)[:, None] + 1e-12); self.side = side_of(self.fn)
        self.pos = np.full((SIZE, SIZE, 3), np.nan, np.float32); self.nrm = np.zeros((SIZE, SIZE, 3), np.float32); self.who = np.full((SIZE, SIZE), -1, np.int8); self.part = np.full((SIZE, SIZE), -1, np.int8)
        for grow in (3., 0.):                                                                # a rim of 3 pixels round every side first, so nothing shows at the seams
            for t in range(len(self.p)): self.fill(t, grow)
        self.height = np.zeros((SIZE, SIZE), np.float32); self.light = np.ones((SIZE, SIZE), np.float32); self.metal = np.zeros((SIZE, SIZE), np.float32); self.gloss = np.full((SIZE, SIZE), .40, np.float32); self.ao = np.ones((SIZE, SIZE), np.float32)

    def fill(self, t, grow):
        a = lay(self.p[t], NAMES[self.side[t]]); lo = np.maximum(np.floor(a.min(0) - grow).astype(int), 0); hi = np.minimum(np.ceil(a.max(0) + grow).astype(int) + 1, SIZE)
        X, Y = np.meshgrid(np.arange(lo[0], hi[0]) + .5, np.arange(lo[1], hi[1]) + .5); d = (a[1, 0] - a[0, 0]) * (a[2, 1] - a[0, 1]) - (a[2, 0] - a[0, 0]) * (a[1, 1] - a[0, 1])
        if abs(d) < 1e-6 or X.size == 0: return
        w1 = ((X - a[0, 0]) * (a[2, 1] - a[0, 1]) - (a[2, 0] - a[0, 0]) * (Y - a[0, 1])) / d; w2 = ((a[1, 0] - a[0, 0]) * (Y - a[0, 1]) - (X - a[0, 0]) * (a[1, 1] - a[0, 1])) / d; w0 = 1 - w1 - w2
        edges = [np.linalg.norm(a[(i + 2) % 3] - a[(i + 1) % 3]) / abs(d) for i in range(3)]; m = (w0 >= -grow * edges[0] - 1e-6) & (w1 >= -grow * edges[1] - 1e-6) & (w2 >= -grow * edges[2] - 1e-6)
        if grow: m &= self.who[lo[1]:hi[1], lo[0]:hi[0]] < 0
        if not m.any(): return
        w = np.stack([w0, w1, w2], -1)[m]; s = np.s_[lo[1]:hi[1], lo[0]:hi[0]]; self.pos[s][m] = w @ self.p[t]; self.nrm[s][m] = w @ self.n[t]; self.who[s][m] = self.side[t]; self.part[s][m] = self.door[t]

    # ---------- what is on it ----------

    def groove(self, d, wide=.007, deep=.0022, dark=.80):
        """A seam: d is the distance from its middle (m)."""
        k = smooth(1 - np.abs(np.nan_to_num(d, nan=9.)) / wide); self.height -= deep * k; self.light *= 1 - (1 - dark) * k; self.ao *= 1 - .35 * k
        near = smooth(1 - np.abs(np.nan_to_num(d, nan=9.)) / (wide * 5)); self.light *= 1 - .035 * near; self.gloss -= .03 * near

    def ring(self, z, on=None, zig=0., step=.6):
        """A frame's seam round the whole pod at z; zigzag as on stealthy skins where asked."""
        x, y, w = self.pos[..., 0], self.pos[..., 1], self.pos[..., 2]; across = np.where(np.isin(self.who, (0, 3, 4, 5)), x, y); d = w - z
        if zig: q = across / step; d = d - zig * (np.abs((q - np.floor(q)) * 2 - 1) * 2 - 1); d = d / np.hypot(1, 4 * zig / step)
        d = np.where(np.isin(self.who, (4, 5)), np.nan, d); self.groove(d if on is None else np.where(on, d, np.nan))

    def hatch(self, side, cu, cv, w, h, r=.03, screws=True, light=1., raised=0.):
        """An access panel with round corners, centred at (cu, cv) in the side's own two directions (m)."""
        _, u, v, *_ = SIDES[side]; a = self.pos @ np.array(u, np.float32) - cu; b = self.pos @ np.array(v, np.float32) - cv; here = self.who == NAMES.index(side)
        qx, qy = np.abs(a) - w / 2 + r, np.abs(b) - h / 2 + r; d = np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r; d = np.where(here, d, np.nan)
        self.groove(d, .0065, .0016, .82); inside = np.nan_to_num(d, nan=9.) < 0; self.light[inside] *= light; self.height[inside] += raised
        if screws:
            for sx in np.unique(np.round(np.linspace(-1, 1, max(2, int(w / .22) + 1)), 4)):
                for sy in np.unique(np.round(np.linspace(-1, 1, max(2, int(h / .22) + 1)), 4)):
                    if abs(sx) < 1 and abs(sy) < 1: continue
                    e = np.where(here, np.hypot(a - sx * (w / 2 - .028), b - sy * (h / 2 - .028)), 9.); k = smooth(1 - e / .011); self.metal += .55 * k; self.light *= 1 - .25 * k; self.height -= .0006 * k
        return a, b, np.where(here, d, 9.)

    def louvre(self, side, cu, cv, n, pitch=.10, w=.045, h=.30, lean=.35):
        """A row of cooling slots."""
        a, b, d = self.hatch(side, cu, cv, n * pitch + .12, h + .14, .05, True, .96)
        for i in range(n):
            e = a - (i - (n - 1) / 2) * pitch - lean * b; q = np.maximum(np.abs(e) / np.hypot(1, lean) - w / 2, np.abs(b) - h / 2); k = np.where(d < 0, smooth(-q / .008 + .5), 0); self.light *= 1 - .82 * k; self.ao *= 1 - .7 * k; self.height -= .006 * k; self.metal *= 1 - k; self.gloss -= .2 * k * self.gloss

    def write(self, side, cu, cv, text, size, turn=0, strength=.62, font="arialbd.ttf"):
        """A stencil; size is the height of its capitals (m)."""
        try: f = ImageFont.truetype(font, 96)
        except OSError: f = ImageFont.load_default(96)
        box = ImageDraw.Draw(Image.new("L", (4, 4))).textbbox((0, 0), text, font=f); im = Image.new("L", (box[2] - box[0] + 8, box[3] - box[1] + 8)); ImageDraw.Draw(im).text((4 - box[0], 4 - box[1]), text, 255, font=f)
        *_, s = SIDES[side]; k = size * s / (box[3] - box[1]); im = im.resize((max(int(im.width * k), 1), max(int(im.height * k), 1)), Image.LANCZOS); q = np.rot90(np.asarray(im, np.float32) / 255, turn // 90)[::-1]
        if side in ("left", "top"): q = q[:, ::-1]                                          # seen from outside, the nose is on the left there
        _, u, v, (mu, mv), (x, y), s = SIDES[side]; x0, y0 = int(x + (cu - mu) * s - q.shape[1] / 2), int(y + (cv - mv) * s - q.shape[0] / 2); self.light[y0:y0 + q.shape[0], x0:x0 + q.shape[1]] *= 1 - strength * q

    def wear(self, d, wide, amount, seed):
        """Bare metal along an edge, broken up."""
        n = noise((SIZE, SIZE), 260, seed) * .6 + noise((SIZE, SIZE), 700, seed + 1) * .4; k = smooth((1 - np.nan_to_num(d, nan=9.) / wide) * 1.6 - (1 - n) * 1.25) * amount; self.metal = np.maximum(self.metal, k); self.light *= 1 + .22 * k; self.gloss += .10 * k

    def edges(self, keep, cell=4000):
        """Distance (m) of every point to the nearest of these segments (n x 2 x 3), up to 0.4 m."""
        out = np.full((SIZE, SIZE), 9., np.float32); seg = np.asarray(keep, float)
        for a, b in seg:
            lo, hi = np.minimum(a, b) - .3, np.maximum(a, b) + .3; m = np.where(np.all((self.pos >= lo) & (self.pos <= hi), -1))
            if len(m[0]) == 0: continue
            p = self.pos[m]; e = b - a; t = np.clip((p - a) @ e / (e @ e + 1e-12), 0, 1); d = np.linalg.norm(p - a - t[:, None] * e, axis=1); out[m] = np.minimum(out[m], d)
        return out

    def outline(self, keep, sharp=None):
        """Border edges of some triangles; with `sharp` also those inside where the faces turn by more than that (degrees)."""
        T, F = self.p[keep], self.fn[keep]; seen = {}
        for f, t in enumerate(T):
            for i in range(3):
                a, b = tuple(np.round(t[i], 3)), tuple(np.round(t[(i + 1) % 3], 3)); seen.setdefault((min(a, b), max(a, b)), []).append(f)
        return [k for k, v in seen.items() if len(v) == 1 or (sharp and len(v) == 2 and F[v[0]] @ F[v[1]] < np.cos(np.radians(sharp)))]


def paint():
    s = Skin(); x, y, z = s.pos[..., 0], s.pos[..., 1], s.pos[..., 2]; belly, sides, top = s.who == 0, (s.who == 1) | (s.who == 2), s.who == 3; shape = (SIZE, SIZE)
    # the skin itself: softly uneven as sheet metal over frames is, streaked by the airflow
    frames = np.sin((z + .4) * np.pi / .78) ** 2; s.height += .0012 * np.nan_to_num(frames) + .0035 * noise(shape, 26, 1, (2.2, 1)) + .0007 * noise(shape, 90, 2, (3, 1))
    streak = noise(shape, 420, 3, (16, 1)); cloud = noise(shape, 22, 4) * .6 + noise(shape, 70, 5) * .4; grain = noise(shape, 900, 6)
    s.light *= .965 + .05 * cloud + .010 * (streak - .5) + .018 * (grain - .5); s.gloss += .08 * (cloud - .5) + .035 * (streak - .5) + .05 * (grain - .5); s.metal += .012 * smooth(cloud * 1.6 - .9)
    # frames and stringers
    hull = s.part == 0; doors = s.part > 0; upper = sides & (y > -1.30)
    s.ring(5.30, hull, .075, .62); s.ring(-5.15, hull, .075, .62)
    for q in (-3.3, -1.4, .8, 2.6, 4.0): s.ring(q, hull & (y > -1.30))
    s.groove(np.where(upper & (z > -5.15) & (z < 5.3), y + .52, np.nan)); s.groove(np.where(top & (z > -3.3) & (z < 4.0), np.abs(x) - .72, np.nan))
    # the doors: their rim, a stiffener's line down each, and what is fastened to them
    rim = s.edges(s.outline(s.door > 0)); inner = belly | sides; s.groove(np.where(inner, rim, np.nan), .010, .004, .55); s.wear(np.where(doors, rim, np.nan), .035, .5, 20); s.wear(np.where(inner & hull, rim, np.nan), .020, .35, 30)
    for q in (-2.4, -.9, .6, 2.1, 3.6): s.groove(np.where(doors & (belly | sides) & (np.abs(x) > .10), z - q, np.nan), .006, .0012, .88)
    s.groove(np.where(doors & belly & (z > -3.6) & (z < 4.2), np.abs(x) - .80, np.nan), .006, .0012, .88)
    # the nose's lip and the tail's tip rubbed bright
    s.wear(np.where(hull, np.minimum(np.maximum(6.42 - z, 0), np.maximum(z + 6.16, 0)), np.nan), .10, .55, 40)
    # access panels and cooling slots
    for side in ("left", "right"):
        s.louvre(side, 3.30, -.86, 7); s.hatch(side, 1.75, -.92, .52, .40); s.hatch(side, -2.35, -.92, .58, .42); s.hatch(side, -3.95, -1.02, .32, .30); s.hatch(side, -.15, -.90, .30, .22, screws=False); s.hatch(side, .30, -.90, .30, .22, screws=False)
    for q in (3.3, -3.0): s.hatch("top", q, 0, .7, .56)
    s.hatch("top", 2.72, .0, .22, .16, screws=False)
    # stencils
    for side in ("left", "right"):
        s.write(side, 1.75, -1.19, "GROUND POWER 28 V", .035); s.write(side, -2.35, -1.20, "FUEL  JP-8  2X 900 L", .035); s.write(side, -3.95, -1.235, "ARM / SAFE", .030)
        s.write(side, .08, -1.09, "SAFETY PINS", .032); s.write(side, .3, -1.78, "KEEP CLEAR OF DOORS", .075, strength=.55)
        for q in (-2.6, 3.4): s.write(side, q, -1.78, "NO STEP", .055, strength=.5)
    s.write("top", 1.9, -1.08, "NO STEP", .07, 0, .5); s.write("top", -1.9, 1.08, "NO STEP", .07, 180, .5)
    # shade: under the wing beside the pylon, and in the grooves (done above)
    dz = np.maximum(np.maximum(z - 2.2, -1.9 - z), 0); dx = np.maximum(np.abs(x) - .25, 0); foot = np.hypot(dx, dz); near = np.where(top, np.exp(-foot / .16), 0); s.ao *= 1 - .55 * np.nan_to_num(near); s.light *= 1 - .22 * np.nan_to_num(np.where(top, np.exp(-foot / .09), 0))
    s.ao *= np.where(top, .86, 1)
    # oil and dust: from the doors' gap and the slots, back along the belly
    d = np.where(belly & doors, np.exp(-np.abs(x) / .10), 0) * smooth((4.6 - z) / 7) * (.4 + .6 * noise(shape, 200, 50, (9, 1))); s.light *= 1 - .16 * np.nan_to_num(d); s.gloss += .10 * np.nan_to_num(d)
    k = np.isfinite(x)
    # the height as a normal (metres to slope)
    per = np.where(s.who == 4, SIDES["nose"][5], np.where(s.who == 5, SIDES["tail"][5], SCALE)).astype(np.float32); gy, gx = np.gradient(s.height); gx, gy = gx * per, gy * per
    edge = ~k; edge = np.asarray(Image.fromarray(edge.astype(np.uint8) * 255).filter(ImageFilter.MaxFilter(5))) > 0; gx[edge] = gy[edge] = 0
    n = np.stack([-gx, -gy, np.ones(shape, np.float32)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    normal = np.stack([n[..., 0] * .5 + .5, n[..., 1] * .5 + .5, np.clip(s.ao, 0, 1)], -1); surface = np.stack([np.clip(s.light, 0, 1.25) * .8, np.clip(s.metal, 0, 1), np.clip(s.gloss, .05, .95)], -1)
    normal[~k] = (.5, .5, 1); surface[~k] = (.78, 0, .4); return s, normal, surface


def image(a): return Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)[::-1])


if __name__ == "__main__":
    s, normal, surface = paint(); src = HERE.parent / "src"; image(normal).save(src / "pod_normal.png", optimize=True); image(surface).save(src / "pod_surface.jpg", quality=93, subsampling=0)
    covered = (s.part >= 0).mean(); print(f"covered {covered:.0%}; " + ", ".join(f"{f} {(src / f).stat().st_size // 1024} KB" for f in ("pod_normal.png", "pod_surface.jpg")))
    for i, n in enumerate(NAMES):
        w = np.argwhere(s.who == i); print(f"  {n:6} pixels x {w[:, 1].min()}..{w[:, 1].max()}, y {w[:, 0].min()}..{w[:, 0].max()}")
    if len(sys.argv) > 2: d = Path(sys.argv[2]); image(normal).save(d / "pod_n.png"); image(surface[..., :1].repeat(3, -1)).save(d / "pod_l.png"); image(surface).save(d / "pod_s.png"); np.savez(d / "pod_pos.npz", pos=s.pos, who=s.who, nrm=s.nrm)
