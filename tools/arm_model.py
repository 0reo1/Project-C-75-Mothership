"""Builds the arrestor arm's model (src/arm.bin, embedded in the plugin). Metres, Unity's axes (left-handed: x right, y up, z ahead).

  python tools/arm_model.py            writes src/arm.bin
  python tools/arm_model.py preview f  also draws it, assembled, to the picture f

Every solid is laid flat as it is made: its side is a strip (round it, along it), its ends are cut out as they are. tools/arm_skin.py puts
all of these on one texture, paints it, and writes the texture coordinates; run this file, it calls the other.

Pieces: beam (bolted under the rails of the bay's frame, in the hardpoint's frame), pod_beam (the same in a wing pod), boom, stage, wrist, barrel, rod (their +z runs down the
arm), the clamp's head (hangs level), jaw, jack, jackrod (two of each); on the drone's back the grab point: grab_fairing, grab_door_l, grab_door_r, grab_mast.
RecoveryArm.cs and GrabPoint.cs put them together. drone_back.npz is the skin of the drone's back there (triangles and their
texture coordinates): the fairing grows out of it, and its paint and panel lines run on over it.
"""
import struct, sys
from pathlib import Path
import numpy as np

PIVOT = (2.6, 3.6)            # y, z of the boom's hinge
RAIL = 3.085                  # under the top rails of the drop bay's frame
RAM_TOP = (2.82, -0.2)        # y, z of the rams' upper pins
RAM_X, RAM_AT = 0.27, 1.8     # sideways, and how far down the boom they hold it
PAINT, STEEL, CHROME, RUBBER, BRONZE, WHITE, SKIN, BLACK = range(8)
UP, AHEAD = np.array([0, 1., 0]), np.array([0, 0, 1.])


class Piece:
    def __init__(self): self.tri, self.mat, self.flat, self.cut = [], [], [], []      # flat: a triangle's corners on its cut-out (m), or none; cut: which that is

    def quad(self, a, b, c, d, m, flat=None, cut=None):
        self.face([a, b, c], m, flat and [flat[0], flat[1], flat[2]], cut); self.face([a, c, d], m, flat and [flat[0], flat[2], flat[3]], cut)

    def face(self, t, m, flat=None, cut=None):
        t = np.array(t, float)
        if np.linalg.norm(np.cross(t[1] - t[0], t[2] - t[0])) > 1e-10: self.tri.append(t); self.mat.append(m); self.flat.append(None if flat is None else np.array(flat, float)); self.cut.append(cut)

    def add(self, other, move=lambda p: p, flip=False):
        for t, m, f, c in zip(other.tri, other.mat, other.flat, other.cut):
            t = np.array([move(p) for p in t]); self.tri.append(t[::-1] if flip else t); self.mat.append(m); self.flat.append(f[::-1] if flip and f is not None else f); self.cut.append(c)

    def solid(self, rings, m, ends=True, key=None):
        """Skin over closed rings of points (each n x 3), first to last; the winding is put right afterwards. Solids of the same key share their cut-outs."""
        rings = [np.asarray(r, float) for r in rings]; n = len(rings[0]); start = len(self.tri); name = key or f"{id(self)}.{start}"
        round_ = [np.linalg.norm(np.roll(r, -1, 0) - r, axis=1) for r in rings]; u = np.concatenate([[0], np.cumsum(max(round_, key=np.sum))]); v = 0.
        for r0, r1 in zip(rings, rings[1:]):
            w = v + max(np.linalg.norm(r1 - r0, axis=1).mean(), 1e-5)
            for i in range(n): j = (i + 1) % n; self.quad(r0[i], r0[j], r1[j], r1[i], m, [(u[i], v), (u[i + 1], v), (u[i + 1], w), (u[i], w)], name + ".side")
            v = w
        if ends:
            for r, turn, end in ((rings[0], True, ".a"), (rings[-1], False, ".b")):
                c = r.mean(0); axes = np.linalg.svd(r - c)[2][:2]; p = (r - c) @ axes.T; p = p - p.min(0)
                for i, j, k in ear_clip(r): f = (k, j, i) if turn else (i, j, k); self.face([r[q] for q in f], m, [p[q] for q in f], name + end)
        new = np.array(self.tri[start:])                       # outwards: positive volume in this handedness
        if len(new) and np.einsum('ij,ij->i', new[:, 0], np.cross(new[:, 1], new[:, 2])).sum() < 0 and ends:
            for k in range(start, len(self.tri)): self.tri[k] = self.tri[k][::-1]; self.flat[k] = self.flat[k][::-1]


def ear_clip(ring):
    ring = np.asarray(ring, float); c = ring.mean(0)
    _, _, vt = np.linalg.svd(ring - c); p = (ring - c) @ vt[:2].T
    idx = list(range(len(p))); area = sum(p[i][0] * p[i - 1][1] - p[i - 1][0] * p[i][1] for i in idx)
    if area > 0: p = p * [1, -1]
    cr = lambda a, b, q: (b[0] - a[0]) * (q[1] - a[1]) - (b[1] - a[1]) * (q[0] - a[0])
    out, guard = [], 0
    while len(idx) > 3 and guard < 5000:
        guard += 1
        for k in range(len(idx)):
            i, j, l = idx[k - 1], idx[k], idx[(k + 1) % len(idx)]
            if cr(p[i], p[j], p[l]) <= 1e-12: continue
            if any(cr(p[i], p[j], p[q]) >= -1e-12 and cr(p[j], p[l], p[q]) >= -1e-12 and cr(p[l], p[i], p[q]) >= -1e-12 for q in idx if q not in (i, j, l) and not np.allclose(p[q], p[i]) and not np.allclose(p[q], p[l]) and not np.allclose(p[q], p[j])): continue
            out.append((i, j, l)); idx.pop(k); break
        else: idx.pop(0)
    out.append(tuple(idx)); return out


def basis(axis):
    axis = np.asarray(axis, float) / np.linalg.norm(axis); a = np.cross(UP if abs(axis[1]) < .9 else AHEAD, axis); a /= np.linalg.norm(a)
    return a, np.cross(axis, a), axis


def lathe(pc, profile, m, at=(0, 0, 0), axis=(0, 0, 1), seg=28, phase=0.0, ends=True, key=None):
    """profile: (distance along the axis, radius) ..."""
    a, b, c = basis(axis); th = np.arange(seg) * 2 * np.pi / seg + phase
    pc.solid([np.array(at) + c * z + r * (np.cos(th)[:, None] * a + np.sin(th)[:, None] * b) for z, r in profile], m, ends, key)


def pin(pc, at, axis, length, r, m=STEEL, seg=20, bevel=None):
    b = bevel or r * .18; h = length / 2
    lathe(pc, [(-h, r - b), (-h + b, r), (h - b, r), (h, r - b)], m, at, axis, seg)


def bolt(pc, at, axis, r=.012, m=STEEL):
    lathe(pc, [(0, r * 1.5), (r * .3, r * 1.5)], m, at, axis, 14, key=f"washer{r}")
    lathe(pc, [(r * .3, r * 1.05), (r * 1.05, r * 1.05), (r * 1.25, r * .8)], m, at, axis, 6, .3, key=f"bolt{r}")


def inset(poly, d):
    p = np.asarray(poly, float); n = len(p); out = []
    s = np.sign(sum(p[i - 1][0] * p[i][1] - p[i][0] * p[i - 1][1] for i in range(n)))
    for i in range(n):
        e0, e1 = p[i] - p[i - 1], p[(i + 1) % n] - p[i]; e0 /= np.linalg.norm(e0); e1 /= np.linalg.norm(e1)
        n0, n1 = s * np.array([-e0[1], e0[0]]), s * np.array([-e1[1], e1[0]]); k = n0 + n1; out.append(p[i] + k * d / max(.35, k @ k / 2))
    return np.array(out)


def plate(pc, poly, x0, x1, m, plane="yz", bevel=.004):
    """A bevelled plate: its outline (2 coordinates of `plane`) between x0 and x1 along the third axis."""
    put = {"yz": lambda u, v, w: (w, u, v), "xy": lambda u, v, w: (u, v, w), "xz": lambda u, v, w: (u, w, v)}[plane]
    ring = lambda q, w: np.array([put(u, v, w) for u, v in q]); q = inset(poly, bevel)
    pc.solid([ring(q, x0), ring(poly, x0 + bevel), ring(poly, x1 - bevel), ring(q, x1)], m)


def rounded(w, h, r, n=5, c=(0, 0)):
    return [(c[0] + sx * (w / 2 - r) + r * np.cos(t), c[1] + sy * (h / 2 - r) + r * np.sin(t)) for sx, sy, t0 in ((1, 1, 0), (-1, 1, 1), (-1, -1, 2), (1, -1, 3)) for t in np.linspace(t0, t0 + 1, n) * np.pi / 2]


def box(pc, lo, hi, m, r=.01): plate(pc, rounded(hi[0] - lo[0], hi[1] - lo[1], r, 4, ((hi[0] + lo[0]) / 2, (hi[1] + lo[1]) / 2)), lo[2], hi[2], m, "xy", min(.004, r * .6))


def smooth(points, n):
    """A Catmull-Rom curve through the points."""
    p = np.asarray(points, float); p = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]]); out = []
    for i in range(1, len(p) - 2):
        for t in np.linspace(0, 1, n, endpoint=False):
            out.append(.5 * (2 * p[i] + (p[i + 1] - p[i - 1]) * t + (2 * p[i - 1] - 5 * p[i] + 4 * p[i + 1] - p[i + 2]) * t * t + (3 * p[i] - p[i - 1] - 3 * p[i + 1] + p[i + 2]) * t ** 3))
    return np.array(out + [p[-2]])


def hose(pc, points, r, m=RUBBER, seg=12, n=8, straight=False):
    path = np.asarray(points, float) if straight else smooth(points, n); tan = np.gradient(path, axis=0); tan /= np.linalg.norm(tan, axis=1)[:, None]
    a = basis(tan[0])[0]; th = np.arange(seg) * 2 * np.pi / seg; rings = []
    for p, t in zip(path, tan):
        a = a - t * (a @ t); a /= np.linalg.norm(a); b = np.cross(t, a); rings.append(p + r * (np.cos(th)[:, None] * a + np.sin(th)[:, None] * b))
    pc.solid(rings, m)


def eye(pc, at, r, width, m=STEEL, bush=.55):
    """A bored eye on a cross pin: rounded rim, bronze bush."""
    lathe(pc, [(-width / 2, r * .86), (-width / 2 + .006, r), (width / 2 - .006, r), (width / 2, r * .86)], m, at, (1, 0, 0), 28)
    lathe(pc, [(-width / 2 - .004, r * bush), (width / 2 + .004, r * bush)], BRONZE, at, (1, 0, 0), 22)


def beam():
    p = Piece(); py, pz = PIVOT; ry, rz = RAM_TOP
    top, z0, z1 = 3.02, -.55, 4.05
    i_section = [(-.17, top), (.17, top), (.17, top - .022), (.02, top - .034), (.02, top - .126), (.13, top - .138), (.13, top - .16), (-.13, top - .16), (-.13, top - .138), (-.02, top - .126), (-.02, top - .034), (-.17, top - .022)]
    plate(p, i_section, z0, z1, PAINT, "xy", .003)
    # three bars across the bay carry it: they are bolted under the inner flanges of the frame's top rails (1.41 to 1.55 m to the side, 3.086 up, the
    # same in all four bays and on both sides of each)
    for z in (z0 + .16, 1.62, z1 - .16):
        plate(p, rounded(RAIL - top, .11, .012, 4, ((RAIL + top) / 2, z)), -1.52, 1.52, PAINT, "yz", .003)
        for s in (-1, 1):
            plate(p, rounded(.12, .2, .012, 4, (s * 1.462, z)), top - .008, top, STEEL, "xz", .002)
            for dx, dz in ((-.03, -.032), (.03, -.032), (-.03, .032), (.03, .032)): bolt(p, (s * 1.462 + dx, top - .008, z + dz), (0, -1, 0), .009)
            plate(p, [(s * .165, top - .003), (s * .33, top - .003), (s * .33, top - .02), (s * .165, top - .06)][::s], z - .008, z + .008, PAINT, "xy", .002)     # a knee each side
            for dz in (-.034, .034): bolt(p, (s * .14, top - .022, z + dz), (0, -1, 0), .009)
    for z in np.arange(z0 + .25, z1 - .1, .47):                                       # web stiffeners, bolts in both flanges
        for s in (-1, 1):
            plate(p, [(s * .021, top - .032), (s * .15, top - .026), (s * .118, top - .136), (s * .021, top - .128)][::s], z - .006, z + .006, PAINT, "xy", .002)
            bolt(p, (s * .095, top - .16, z + .1), (0, -1, 0), .010); bolt(p, (s * .095, top - .16, z - .1), (0, -1, 0), .010)
    for s in (-1, 1):                                                                 # the trunnion's cheeks
        cheek = [(top - .16, pz - .3), (top - .16, pz + .24), (py + .03, pz + .1), (py - .05, pz + .075), (py - .09, pz), (py - .06, pz - .075), (py + .03, pz - .11)]
        plate(p, cheek, s * .17 - .015, s * .17 + .015, PAINT)
        plate(p, [(top - .16, pz - .27), (top - .16, pz + .21), (top - .175, pz + .21), (top - .175, pz - .27)], min(s * .185, s * .25), max(s * .185, s * .25), PAINT, bevel=.002)
        for z in (-.2, 0, .14): bolt(p, (s * .218, top - .175, pz + z), (0, -1, 0), .011)
        lathe(p, [(0, .085), (.012, .085), (.018, .078)], STEEL, (s * .185, py, pz), (s, 0, 0), 30)
        for t in np.arange(6) * np.pi / 3: bolt(p, (s * .2, py + .062 * np.cos(t), pz + .062 * np.sin(t)), (s, 0, 0), .006)
        lathe(p, [(0, .044), (.03, .044), (.036, .038)], STEEL, (s * .203, py, pz), (s, 0, 0), 6)
        # brackets of the rams
        for dx in (-.052, .052):
            plate(p, [(top - .02, rz - .13), (top - .02, rz + .13), (ry + .02, rz + .055), (ry - .035, rz + .03), (ry - .05, rz), (ry - .035, rz - .03), (ry + .02, rz - .055)], s * RAM_X + dx - .009, s * RAM_X + dx + .009, PAINT)
        plate(p, rounded(.2, .32, .02, 4, (s * RAM_X, rz)), top - .026, top, PAINT, "xz", .003)
        pin(p, (s * RAM_X, ry, rz), (1, 0, 0), .16, .02)
        for dx in (-1, 1): lathe(p, [(0, .03), (.012, .03)], STEEL, (s * RAM_X + dx * .062, ry, rz), (dx, 0, 0), 6)
    pin(p, (0, py, pz), (1, 0, 0), .4, .042)
    # the valve block and its lines to the hinge and the rams
    box(p, (-.105, top - .25, 2.62), (.105, top - .161, 2.98), STEEL, .012)
    for x in (-.06, 0, .06):
        lathe(p, [(0, .02), (.05, .02), (.055, .024), (.075, .024), (.08, .016)], BRONZE if x == 0 else STEEL, (x, top - .25, 2.7), (0, -1, 0), 12)
    for s in (-1, 1):
        lathe(p, [(0, .017), (.03, .017), (.03, .012), (.045, .012)], STEEL, (s * .105, top - .205, 2.9), (s, 0, 0), 6)
        hose(p, [(s * .14, top - .205, 2.9), (s * .19, top - .215, 2.98), (s * .235, top - .27, 3.2), (s * .262, py + .05, pz - .1), (s * .256, py, pz)], .011)
        lathe(p, [(0, .02), (.028, .02)], STEEL, (s * .238, py, pz), (s, 0, 0), 6)
        hose(p, [(s * .105, top - .19, 2.72), (s * .16, top - .19, 2.66), (s * .165, top - .19, 2.4), (s * .165, top - .19, .5), (s * .19, top - .19, .15), (s * RAM_X, ry + .1, rz + .2)], .009, STEEL, 10, 6)
        for z in np.arange(.6, 2.5, .47): box(p, (min(s * .125, s * .182), top - .206, z - .012), (max(s * .125, s * .182), top - .158, z + .012), RUBBER, .005)
    return p


POD_PIVOT = (2.42, 3.6)       # a wing pod's roof slopes down ahead: the hinge is lower there


def pod_beam():
    """What holds the arm in a wing pod: a box and two plates on its roof instead of the beam."""
    p = Piece(); py, pz = POD_PIVOT; ry, rz = RAM_TOP
    plate(p, rounded(.46, .56, .03, 4, (0, pz)), 2.55, 2.6, PAINT, "xz", .004)
    # the box between the hinge's plate and the roof, which slopes down ahead; its walls end inside the shell (5.5 cm)
    roof = lambda z: np.interp(z, [3.3, 3.45, 3.6, 3.75, 3.87], [2.825, 2.803, 2.779, 2.753, 2.732])
    a, b = pz - .245, pz + .245; line = np.linspace(a, b, 5)
    for s in (-1, 1):
        plate(p, [(2.596, a), (2.596, b)] + [(roof(z) + .025, z) for z in line[::-1]], s * .17 - .012, s * .17 + .012, PAINT)
        plate(p, [(roof(z) - .012, z) for z in line] + [(roof(z) + .008, z) for z in line[::-1]], min(s * .178, s * .25), max(s * .178, s * .25), PAINT, bevel=.002)
        for z in (-.18, -.06, .06, .18): bolt(p, (s * .216, roof(pz + z) - .012, pz + z), (0, -1, 0), .010)
        for z in (-.12, .12): plate(p, [(s * .18, 2.602), (s * .222, 2.602), (s * .222, 2.61), (s * .19, roof(pz + z) - .012), (s * .18, roof(pz + z) - .012)][::s], pz + z - .006, pz + z + .006, PAINT, "xy", .002)
    for z in (a + .02, b - .02): plate(p, [(-.16, 2.596), (.16, 2.596), (.16, roof(z) + .02), (-.16, roof(z) + .02)], z - .01, z + .01, PAINT, "xy", .002)
    for s in (-1, 1):
        plate(p, [(2.57, pz - .2), (2.57, pz + .2), (py + .03, pz + .09), (py - .05, pz + .07), (py - .085, pz), (py - .05, pz - .07), (py + .03, pz - .09)], s * .17 - .015, s * .17 + .015, PAINT)
        for z in (-.2, -.07, .07, .2): bolt(p, (s * .205, 2.55, pz + z), (0, -1, 0), .010)
        lathe(p, [(0, .08), (.012, .08), (.018, .073)], STEEL, (s * .185, py, pz), (s, 0, 0), 30); lathe(p, [(0, .044), (.03, .044), (.036, .038)], STEEL, (s * .203, py, pz), (s, 0, 0), 6)
        plate(p, rounded(.22, .34, .02, 4, (s * RAM_X, rz)), 2.888, 2.985, PAINT, "xz", .003)
        for dx in (-.052, .052): plate(p, [(2.9, rz - .12), (2.9, rz + .12), (ry + .02, rz + .055), (ry - .035, rz + .03), (ry - .05, rz), (ry - .035, rz - .03), (ry + .02, rz - .055)], s * RAM_X + dx - .009, s * RAM_X + dx + .009, PAINT)
        pin(p, (s * RAM_X, ry, rz), (1, 0, 0), .16, .02)
        for dx in (-1, 1): lathe(p, [(0, .03), (.012, .03)], STEEL, (s * RAM_X + dx * .062, ry, rz), (dx, 0, 0), 6)
        hose(p, [(s * .09, 2.86, .62), (s * .16, 2.86, .5), (s * .2, 2.86, .25), (s * RAM_X, ry + .06, rz + .22)], .009, STEEL, 10, 6)
    pin(p, (0, py, pz), (1, 0, 0), .4, .042); box(p, (-.105, 2.81, .6), (.105, 2.985, .96), STEEL, .012)
    return p


def boom():
    p = Piece()
    eye(p, (0, 0, 0), .105, .28, PAINT, .5)
    lathe(p, [(.05, .088), (.12, .092), (.3, .125), (.36, .125)], PAINT, seg=36)
    for z in (.36, 2.86): lathe(p, [(z - .012, .125), (z - .006, .1305), (z + .006, .1305), (z + .012, .125)], PAINT, seg=36)     # weld beads
    lathe(p, [(.3, .125), (2.93, .125)], PAINT, seg=36)
    for z in (.9, 1.35, 2.3): lathe(p, [(z - .02, .1265), (z - .02, .1285), (z + .02, .1285), (z + .02, .1265)], STEEL, seg=36)     # bands holding the lines
    # the collar the rams hold, with its trunnions
    lathe(p, [(RAM_AT - .1, .127), (RAM_AT - .085, .15), (RAM_AT + .085, .15), (RAM_AT + .1, .127)], STEEL, seg=36)
    for s in (-1, 1):
        lathe(p, [(.13, .055), (.17, .05), (.2, .034), (RAM_X + .05, .034), (RAM_X + .056, .028)], STEEL, (0, 0, RAM_AT), (s, 0, 0), 24)
        lathe(p, [(0, .042), (.014, .042), (.018, .036)], STEEL, (s * (RAM_X + .04), 0, RAM_AT), (s, 0, 0), 6)
    for t in (np.pi / 4, 3 * np.pi / 4, 5 * np.pi / 4, 7 * np.pi / 4): bolt(p, (.149 * np.cos(t), .149 * np.sin(t), RAM_AT), (np.cos(t), np.sin(t), 0), .010)
    # gland: flange, twelve bolts, castellated nut, bronze wiper
    lathe(p, [(2.9, .125), (2.905, .158), (2.94, .158), (2.946, .152)], STEEL, seg=36)
    for t in np.arange(12) * np.pi / 6: bolt(p, (.142 * np.cos(t), .142 * np.sin(t), 2.945), (0, 0, 1), .007)
    lathe(p, [(2.94, .126), (3.06, .126), (3.068, .118)], STEEL, seg=12, phase=.13)
    lathe(p, [(3.06, .112), (3.1, .112), (3.112, .1005)], BRONZE, seg=36)
    # two hydraulic lines along the top, with clamps and end fittings
    for s in (-1, 1):
        hose(p, [(s * .09, .055, .1), (s * .075, .115, .3), (s * .045, .142, .5), (s * .045, .142, 1.6), (s * .06, .158, 1.72), (s * .06, .16, 1.88), (s * .045, .142, 2.02), (s * .045, .142, 2.78)], .0095, STEEL, 10, 6)
        lathe(p, [(0, .016), (.05, .016)], BRONZE, (s * .045, .142, 2.76), (0, 0, 1), 6)
        hose(p, [(s * .045, .142, 2.8), (s * .045, .142, 2.86), (s * .045, .13, 2.89)], .0095, STEEL, 10, 4)
    for z in (.62, 1.1, 1.35, 2.1, 2.3, 2.62): box(p, (-.068, .122, z - .014), (.068, .158, z + .014), RUBBER, .006); bolt(p, (0, .158, z), (0, 1, 0), .006)
    return p


def stage():
    p = Piece()
    lathe(p, [(0, .09), (.01, .098), (2.6, .098)], CHROME, seg=36)
    lathe(p, [(2.575, .098), (2.582, .122), (2.615, .122), (2.62, .117)], STEEL, seg=36)
    for t in np.arange(8) * np.pi / 4 + .2: bolt(p, (.11 * np.cos(t), .11 * np.sin(t), 2.618), (0, 0, 1), .0055)
    lathe(p, [(2.61, .1), (2.7, .1), (2.706, .094)], STEEL, seg=12, phase=.1)
    lathe(p, [(2.7, .088), (2.735, .088), (2.745, .0755)], BRONZE, seg=36)
    return p


# The clamp. Its head hangs level from the wrist; the origin is what it holds, the middle of the bail's bar. Two jaws close on the
# bar from ahead and behind, each pushed shut by a small jack. (y, z), the front one of each pair:
HEAD = .40                                                                              # the wrist's pin, above the bar
JAW, JACK_TOP, JACK_AT = (.17, .075), (.32, .105), (.10, .135)                          # the jaw's pin; the jack's pins on the head and on the closed jaw
HOLD = .0305                                                                            # the jaws' inner radius, on the bar's bronze sleeve


def about(y, z, r, t0, t1, n=12): return [(y + r * np.sin(t), z + r * np.cos(t)) for t in np.radians(np.linspace(t0, t1, n))]


def wrist():
    """The end of the arm, +z down the arm, the pin at the origin."""
    p = Piece()
    lathe(p, [(-2.4, .068), (-2.39, .073), (-.8, .073)], CHROME, seg=32)
    z = -.8
    for k in range(4): lathe(p, [(z, .0735), (z + .004, .076), (z + .106, .076), (z + .11, .0735)], WHITE if k % 2 == 0 else BLACK, seg=32); z += .11
    lathe(p, [(-.362, .074), (-.357, .094), (-.317, .094), (-.312, .089)], STEEL, seg=32)
    for t in np.arange(8) * np.pi / 4: bolt(p, (.083 * np.cos(t), .083 * np.sin(t), -.359), (0, 0, -1), .0055)
    lathe(p, [(-.312, .066), (-.300, .066)], BRONZE, seg=32)
    lathe(p, [(-.300, .084), (-.294, .088), (-.262, .088), (-.235, .066), (-.17, .052)], STEEL, seg=32)
    box(p, (-.078, -.046, -.185), (.078, .046, -.1), STEEL, .014)
    for x in (-1, 1):
        plate(p, [(-.046, -.18), (-.046, -.06)] + about(0, 0, .05, -80, 80, 16) + [(.046, -.06), (.046, -.18)], min(x * .057, x * .077), max(x * .057, x * .077), STEEL, bevel=.003)
        for y in (-.026, .026): bolt(p, (x * .077, y, -.14), (x, 0, 0), .007)
        lathe(p, [(0, .034), (.009, .034), (.012, .03)], STEEL, (x * .077, 0, 0), (x, 0, 0), 24)
        lathe(p, [(.012, .027), (.028, .027), (.031, .023)], STEEL, (x * .077, 0, 0), (x, 0, 0), 6)
    pin(p, (0, 0, 0), (1, 0, 0), .2, .019)
    return p


def head():
    p = Piece(); jy, jz = JAW; ty, tz = JACK_TOP
    eye(p, (0, HEAD, 0), .044, .104, STEEL, .56)
    lathe(p, [(.30, .052), (.306, .064), (.33, .064), (.336, .058), (.338, .038), (.375, .032)], STEEL, axis=(0, 1, 0), seg=32)
    for t in np.arange(8) * np.pi / 4 + .39: bolt(p, (.051 * np.cos(t), .334, .051 * np.sin(t)), (0, 1, 0), .0048)
    box(p, (-.047, .212, -.062), (.047, .302, .062), PAINT, .008)
    cheek = [(.142, -.052), (.105, -.026), (.105, .026), (.142, .052)] + about(jy, jz, .037, -70, 40, 9) + [(.30, .064), (.30, -.064)] + [(y, -z) for y, z in about(jy, jz, .037, -70, 40, 9)[::-1]]
    for x in (-1, 1):
        plate(p, cheek, min(x * .047, x * .059), max(x * .047, x * .059), PAINT, bevel=.0025)
        for z in (-1, 1):
            lathe(p, [(0, .026), (.006, .026), (.008, .023)], STEEL, (x * .059, jy, z * jz), (x, 0, 0), 24)
            lathe(p, [(.007, .019), (.018, .019), (.02, .016)], STEEL, (x * .059, jy, z * jz), (x, 0, 0), 6)
            bolt(p, (x * .059, .275, z * .038), (x, 0, 0), .0065)
        bolt(p, (x * .059, .232, 0), (x, 0, 0), .0065)
    for z in (-1, 1): pin(p, (0, jy, z * jz), (1, 0, 0), .126, .0145)
    # the saddle that comes to rest on the bar, with its bronze shoe
    plate(p, [(.215, -.028), (.075, -.028), (.046, -.024), (.037, -.012), (.037, .012), (.046, .024), (.075, .028), (.215, .028)], -.041, .041, STEEL, bevel=.003)
    arc = np.radians(np.linspace(52, 128, 9)); ring = [(HOLD * np.sin(t), HOLD * np.cos(t)) for t in arc] + [(.0385 * np.sin(t), .0385 * np.cos(t)) for t in arc[::-1]]
    plate(p, ring, -.038, .038, BRONZE, bevel=.0008)
    # brackets for the jacks, and their hoses
    for z in (-1, 1):
        lug = [(ty - .036, z * .055), (ty - .022, z * (tz + .004))] + [(y, z * w) for y, w in about(ty, tz, .017, -60, 110, 9)] + [(ty + .008, z * .055)]
        for x in (-1, 1): plate(p, lug, min(x * .0165, x * .0235), max(x * .0165, x * .0235), STEEL, bevel=.0015)
        pin(p, (0, ty, z * tz), (1, 0, 0), .056, .0075)
        for x in (-1, 1): lathe(p, [(0, .011), (.005, .011)], STEEL, (x * .0245, ty, z * tz), (x, 0, 0), 6)
        lathe(p, [(0, .011), (.012, .011), (.012, .0085), (.02, .0085)], BRONZE, (z * .047, .285, z * .03), (z, 0, 0), 6)
        hose(p, [(z * .066, .285, z * .03), (z * .085, .29, z * .04), (z * .086, .275, z * .085), (z * .06, .262, z * .112), (z * .026, .268, z * .114)], .0062)
    return p


def jaw():
    """The front one, closed; its pin at the origin. The rear one is the same, turned round."""
    p = Piece(); jy, jz = JAW
    inner = [(-HOLD * np.sin(t), HOLD * np.cos(t)) for t in np.radians(np.linspace(88, -24, 15))]
    def outline(d):                                                                     # d: how much thinner the middle is
        return [(y - jy, z - jz) for y, z in inner + [(.05, .036 + d), (.11, .0385 + d)] + about(jy, jz, .0355 - d, 180, 0, 13)
                + [(.12, .1125 - d), (.06, .1105 - d), (.01, .098 - d), (-.035, .073 - d), (-.062 + d, .038), (-.07 + d, .0008)]]
    plate(p, outline(.006), -.027, .027, STEEL, bevel=.001)
    for x in (-1, 1): plate(p, outline(0), min(x * .025, x * .0425), max(x * .025, x * .0425), STEEL, bevel=.0025)
    liner = [(-HOLD * np.sin(t), HOLD * np.cos(t)) for t in np.radians(np.linspace(84, -20, 13))] + [(-(HOLD - .0022) * np.sin(t), (HOLD - .0022) * np.cos(t)) for t in np.radians(np.linspace(-20, 84, 13))]
    plate(p, [(y - jy, z - jz) for y, z in liner], -.039, .039, BRONZE, bevel=.0004)
    ay, az = JACK_AT[0] - jy, JACK_AT[1] - jz
    for x in (-1, 1):
        plate(p, [(ay + .046, .028), (ay + .013, az + .012)] + about(ay, az, .0165, 40, -80, 9) + [(ay - .046, .028)], min(x * .0165, x * .0245), max(x * .0165, x * .0245), STEEL, bevel=.0015)
        lathe(p, [(0, .011), (.005, .011)], STEEL, (x * .0255, ay, az), (x, 0, 0), 6)
        for q in ((-.05, .0), (-.115, -.002)): bolt(p, (x * .0425, *q), (x, 0, 0), .0055)
    pin(p, (0, ay, az), (1, 0, 0), .058, .0075)
    return p


def jack():
    """From its pin on the head, +z towards the jaw."""
    p = Piece(); eye(p, (0, 0, 0), .0145, .03, STEEL, .6)
    lathe(p, [(.010, .009), (.02, .013), (.024, .0175), (.112, .0175), (.114, .019), (.124, .019), (.126, .0165)], PAINT, seg=22)
    lathe(p, [(.112, .0195), (.1245, .0195)], STEEL, seg=8); lathe(p, [(.124, .0118), (.130, .0118), (.132, .0095)], BRONZE, seg=20)
    return p


def jackrod():
    """From its pin on the jaw, back towards the head."""
    p = Piece(); eye(p, (0, 0, 0), .0135, .03, STEEL, .6); lathe(p, [(-.024, .0112), (-.010, .0112)], STEEL, seg=6)
    lathe(p, [(-.118, .0075), (-.116, .0085), (-.02, .0085)], CHROME, seg=20)
    return p


def barrel():
    p = Piece()
    eye(p, (0, 0, 0), .046, .07); lathe(p, [(.03, .03), (.07, .034), (.09, .052)], STEEL, seg=26)
    lathe(p, [(.085, .058), (.09, .0615), (.13, .0615), (.136, .056)], STEEL, seg=26); lathe(p, [(.13, .054), (1.78, .054)], PAINT, seg=30)
    lathe(p, [(1.76, .056), (1.765, .066), (1.81, .066), (1.816, .062)], STEEL, seg=30)
    for t in np.arange(6) * np.pi / 3: bolt(p, (.057 * np.cos(t), .057 * np.sin(t), 1.814), (0, 0, 1), .005)
    lathe(p, [(1.81, .046), (1.865, .046), (1.87, .041)], STEEL, seg=6); lathe(p, [(1.865, .037), (1.885, .037), (1.892, .031)], BRONZE, seg=26)
    for z in (.11, 1.72): box(p, (-.02, .046, z - .024), (.02, .078, z + .024), STEEL, .006); lathe(p, [(0, .013), (.02, .013)], BRONZE, (0, .062, z + (.024 if z < 1 else -.024)), (0, 0, 1 if z < 1 else -1), 6)
    hose(p, [(0, .062, .15), (0, .068, .22), (0, .068, .9), (0, .068, 1.6), (0, .062, 1.68)], .008, STEEL, 10, 6)
    for z in (.5, .95, 1.4): lathe(p, [(z - .012, .0545), (z - .012, .0565), (z + .012, .0565), (z + .012, .0545)], STEEL, seg=30); box(p, (-.014, .054, z - .012), (.014, .08, z + .012), RUBBER, .005)
    return p


def rod():
    p = Piece()
    eye(p, (0, 0, 0), .058, .06, STEEL, .62); lathe(p, [(-.12, .036), (-.09, .04), (-.045, .036)], STEEL, seg=26); lathe(p, [(-.135, .04), (-.115, .04)], STEEL, seg=6)
    lathe(p, [(-1.88, .026), (-1.875, .03), (-.12, .03)], CHROME, seg=26)
    return p


# The grab point. A low fairing on the drone's back, in its own skin; two doors in it, split along the middle, stand open while a
# slim mast swings up out of the dark behind them. On its yoke is the bar for the clamp. Origin: the mast's hinge, a little under the skin.
BAIL_HIGH, BAR = .413, .025                                                              # the bar over the hinge, and its radius
HINGE = np.array([0, .485, -.3])                                                          # from the drone's origin
FRONT, REAR, HALF = .115, -.475, .092                                                     # the doors' opening, ahead, behind and to either side
NOSE, TAIL, WIDE, CROWN = .47, -1.0, .2, .058                                             # the fairing
_back = Path(__file__).resolve().parent / "drone_back.npz"
if not _back.exists(): raise SystemExit("tools/drone_back.npz is missing: it comes from the game's own model and isn't shared; see docs/DETAILS.md")
BACK = np.load(_back)


def back(x, z):
    """The drone's skin at x, z from the hinge: its height there (from the hinge)."""
    P = BACK["p"]; a, b, c = P[:, 0], P[:, 1], P[:, 2]; z = z + HINGE[2]
    d = (b[:, 2] - c[:, 2]) * (a[:, 0] - c[:, 0]) + (c[:, 0] - b[:, 0]) * (a[:, 2] - c[:, 2]); d = np.where(abs(d) < 1e-9, 1e-9, d)
    u = ((b[:, 2] - c[:, 2]) * (x - c[:, 0]) + (c[:, 0] - b[:, 0]) * (z - c[:, 2])) / d; v = ((c[:, 2] - a[:, 2]) * (x - c[:, 0]) + (a[:, 0] - c[:, 0]) * (z - c[:, 2])) / d; w = 1 - u - v
    k = np.where((u > -1e-4) & (v > -1e-4) & (w > -1e-4), u * a[:, 1] + v * b[:, 1] + w * c[:, 1], -9); i = int(np.argmax(k)); return k[i] - HINGE[1], i, (u[i], v[i], w[i])


def paint(q, toward):
    """Texture coordinates of the drone's skin under q; at a seam, of the side `toward` is on."""
    e = (np.asarray(toward) - q) * .02; _, i, w = back(q[0] + e[0], q[2] + e[2]); return np.array(w) @ BACK["uv"][i]


def rise(z):                                                                              # the crown's height along the fairing, and its half width
    f, b = np.clip((NOSE - z) / (NOSE - FRONT - .02), 0, 1), np.clip((z - TAIL) / (REAR - .02 - TAIL), 0, 1); s = lambda t: t * t * (3 - 2 * t)
    return CROWN * s(f) * s(b), WIDE * min(np.sqrt(max(1 - (1 - f) ** 2.2, 0)), (1 - (1 - b) ** 2) ** .8) + 1e-4


def over(x, z):
    h, w = rise(z); q = min(abs(x) / w, 1); return np.array([x, back(x, z)[0] - .002 + h * (1 - q ** 3) ** 2, z])


def notch(x, z):
    """The doors' ends are arrow-shaped, as on any stealthy skin: what is z on a square opening is there instead."""
    k = max(0, 1 - abs(x) / HALF) * .055; return z + k * max(0, 1 - abs(z - FRONT) / .22) - k * max(0, 1 - abs(z - REAR) / .22)


ROWS_IN, COLS = np.linspace(REAR, FRONT, 19), np.linspace(0, 1, 7)


def grab_fairing():
    p = Piece(); rows = np.concatenate([np.linspace(TAIL, REAR, 15)[:-1], ROWS_IN, np.linspace(FRONT, NOSE, 14)[1:]])
    def row(z):
        w = rise(z)[1]; m = min(HALF, w * .62); out = m + (w - m) * np.linspace(0, 1, 9); mid = m * np.linspace(-1, 1, 13); return [over(x, notch(x, z)) for x in np.concatenate([-out[:0:-1], mid, out[1:]])]
    grid = np.array([row(z) for z in rows])
    for i in range(len(rows) - 1):
        open_ = rows[i] >= REAR - 1e-9 and rows[i + 1] <= FRONT + 1e-9
        for k in range(grid.shape[1] - 1):
            if open_ and 8 <= k < 20: continue
            p.quad(grid[i][k], grid[i + 1][k], grid[i + 1][k + 1], grid[i][k + 1], SKIN)
    # the well: its rim, white walls, and a dark floor over the drone's own skin
    edge = [over(-HALF, z) for z in ROWS_IN] + [over(x, notch(x, FRONT)) for x in np.linspace(-HALF, HALF, 13)[1:-1]] + [over(HALF, z) for z in ROWS_IN[::-1]] + [over(x, notch(x, REAR)) for x in np.linspace(HALF, -HALF, 13)[1:-1]]
    foot = [np.array([q[0], back(q[0], q[2])[0] + .0035, q[2]]) for q in edge]; n = len(edge)
    for i in range(n): j = (i + 1) % n; p.quad(edge[i], edge[j], foot[j], foot[i], WHITE)
    for z0, z1 in zip(ROWS_IN, ROWS_IN[1:]):
        for x0, x1 in zip(np.linspace(-HALF, HALF, 13), np.linspace(-HALF, HALF, 13)[1:]):
            f = lambda x, z: np.array([x, back(x, notch(x, z))[0] + .0035, notch(x, z)]); p.quad(f(x0, z0), f(x0, z1), f(x1, z1), f(x1, z0), RUBBER)
    lip = .0045                                                                           # the ledge the doors lie on
    for s in (-1, 1):
        for z0, z1 in zip(ROWS_IN, ROWS_IN[1:]):
            a, b = over(s * HALF, z0) - [0, .007, 0], over(s * HALF, z1) - [0, .007, 0]; q = [a, b, b - [s * lip, 0, 0], a - [s * lip, 0, 0]]; p.quad(*(q if s < 0 else q[::-1]), STEEL)
        for z in (-.38, -.2, -.02): bolt(p, over(s * (HALF + .02), z) - [0, .0015, 0], (0, 1, 0), .0035)
    return p


def hinge_line(s):
    """A door's hinge: its middle, and how it slopes (nose up, radians)."""
    a, b = over(s * HALF, REAR), over(s * HALF, FRONT); return (a + b) / 2, np.arctan2(b[1] - a[1], b[2] - a[2])


def grab_door(s):
    """One door, shut, in the frame of its hinge line."""
    p = Piece(); at, t = hinge_line(s); gap = .0022; rows = np.linspace(REAR + gap, FRONT - gap, 19); xs = s * (gap * .5 + (HALF - gap * 1.5) * COLS[::-1])       # hinge side first
    into = lambda q: np.array([q[0] - at[0], (q[1] - at[1]) * np.cos(t) - (q[2] - at[2]) * np.sin(t), (q[1] - at[1]) * np.sin(t) + (q[2] - at[2]) * np.cos(t)])
    top = np.array([[over(x, notch(x, z)) for x in xs] for z in rows]); low = top - [0, .005, 0]; low[:, 1:-1] -= [0, .002, 0]
    q = Piece()
    for i in range(len(rows) - 1):
        for k in range(len(xs) - 1): f = (top[i][k], top[i + 1][k], top[i + 1][k + 1], top[i][k + 1]); g = (low[i][k], low[i][k + 1], low[i + 1][k + 1], low[i + 1][k]); q.quad(*(f if s < 0 else f[::-1]), SKIN); q.quad(*(g if s < 0 else g[::-1]), WHITE)
    rim = [(i, 0) for i in range(len(rows))] + [(len(rows) - 1, k) for k in range(1, len(xs))] + [(i, len(xs) - 1) for i in range(len(rows) - 2, -1, -1)] + [(0, k) for k in range(len(xs) - 2, 0, -1)]
    for a, b in zip(rim, rim[1:] + rim[:1]): f = (top[a], low[a], low[b], top[b]); q.quad(*(f if s < 0 else f[::-1]), STEEL)
    for z in (-.4, -.24, -.08, .06):                                                      # ribs inside, and the hinges' goosenecks
        u, v = s * .016, s * (HALF - .012); y = lambda x: over(x, z)[1] - .0065
        for a, b in (((u, .0), (v, .0)),): q.solid([np.array([[a[0], y(a[0]), z - .004], [a[0], y(a[0]), z + .004], [a[0], y(a[0]) - .006, z + .003], [a[0], y(a[0]) - .006, z - .003]]), np.array([[b[0], y(b[0]), z - .004], [b[0], y(b[0]), z + .004], [b[0], y(b[0]) - .009, z + .003], [b[0], y(b[0]) - .009, z - .003]])], STEEL)
    p.add(q, into); p.skin = lambda v: np.array([v[0] + at[0], 0, at[2] + v[2] * np.cos(t) - v[1] * np.sin(t)]); return p


def wing_section(lead, trail, half, x=0., square=0., n=15):
    """A symmetrical aerofoil's outline as points (x, z), or towards a rounded oblong."""
    c = (1 - np.cos(np.linspace(0, np.pi, n))) / 2; y = (.2969 * np.sqrt(c) - .126 * c - .3516 * c ** 2 + .2843 * c ** 3 - .1036 * c ** 4) / .1; y[-1] = .06; y = y + (np.maximum(1 - abs(2 * c - 1) ** 7, .0) ** (1 / 7) - y) * square; z = lead + (trail - lead) * c
    return [(x + half * a, b) for a, b in zip(y, z)] + [(x - half * a, b) for a, b in zip(y[::-1], z[::-1])][:-1]


def grab_mast():
    """Raised: the bar BAIL_HIGH over the hinge."""
    p = Piece(); h = BAIL_HIGH; level = lambda y, sec: np.array([(x, y, z) for x, z in sec]); lerp = lambda t, a, b: a + (b - a) * t
    rings = [level(y, wing_section(lead, trail, half)) for y, lead, trail, half in ((-.03, .060, -.080, .014), (.02, .078, -.088, .0155), (.06, .078, -.088, .015), (.14, .066, -.080, .0135), (.20, .055, -.072, .013))]
    for t in np.linspace(0, 1, 13)[1:]:                                                    # flaring out to the yoke, round to either side
        w = lerp(1 - np.cos(t * np.pi / 2), .013, .0718); rings.append(level(.20 + .105 * np.sin(t * np.pi / 2), wing_section(lerp(t, .055, .041), lerp(t, -.072, -.049), w, 0, t ** 1.5)))
    rings.append(level(.3075, wing_section(.038, -.046, .0695, 0, 1.))); p.solid(rings, STEEL)
    # a brace behind it, down into the well
    lathe(p, [(0, .0095), (.075, .0095), (.078, .0075)], STEEL, (0, .168, -.066), (0, -.66, -.75), 16); lathe(p, [(.07, .006), (.2, .006)], CHROME, (0, .168, -.066), (0, -.66, -.75), 14)
    for s in (-1, 1): plate(p, [(.19, -.066), (.182, -.092), (.160, -.088), (.150, -.066)], min(s * .010, s * .0135), max(s * .010, s * .0135), STEEL, bevel=.001)
    for s in (-1, 1):
        x = s * .0635; p.solid([level(y, wing_section(a, b, w, x, 1.)) for y, a, b, w in ((.301, .0365, -.0445, .0076), (.328, .0355, -.042, .0075), (.36, .0345, -.037, .0074), (.39, .033, -.034, .0074), (h - .002, .032, -.032, .0074))], STEEL)
        eye(p, (x, h, 0), .034, .0165, STEEL, .5); lathe(p, [(0, .0185), (.004, .0185), (.0055, .0165)], CHROME, (s * .0718, h, 0), (s, 0, 0), 24); lathe(p, [(.004, .010), (.009, .010), (.0105, .008)], STEEL, (s * .0718, h, 0), (s, 0, 0), 6)
    lathe(p, [(-.057, BAR), (.057, BAR)], CHROME, (0, h, 0), (1, 0, 0), 26); lathe(p, [(-.05, BAR + .0015), (-.046, BAR + .004), (.046, BAR + .004), (.05, BAR + .0015)], BRONZE, (0, h, 0), (1, 0, 0), 26)
    lathe(p, [(-.075, .024), (-.070, .029), (.070, .029), (.075, .024)], STEEL, (0, 0, 0), (1, 0, 0), 28)
    for y in (.09, .115): lathe(p, [(0, .0045), (.0012, .0045)], CHROME, (.0132, y, .012), (1, 0, 0), 10); lathe(p, [(0, .0045), (.0012, .0045)], CHROME, (-.0132, y, .012), (-1, 0, 0), 10)
    return p


PIECES = dict(beam=beam, pod_beam=pod_beam, boom=boom, stage=stage, wrist=wrist, head=head, jaw=jaw, jack=jack, jackrod=jackrod, barrel=barrel, rod=rod, grab_fairing=grab_fairing, grab_door_l=lambda: grab_door(-1), grab_door_r=lambda: grab_door(1), grab_mast=grab_mast)


def finish(pc, crease=38):
    """Its triangles, their materials, and at every corner a normal, smooth across edges flatter than `crease` degrees, hard elsewhere."""
    T, M = np.array(pc.tri), np.array(pc.mat); fn = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); unit = fn / np.linalg.norm(fn, axis=1)[:, None]
    key = np.round(T.reshape(-1, 3) * 1e5).astype(np.int64); _, inv = np.unique(key, axis=0, return_inverse=True); inv = inv.reshape(-1); around = {}
    for c, v in enumerate(inv): around.setdefault(v, []).append(c // 3)
    cos = np.cos(np.radians(crease)); N = np.zeros_like(T)
    for f in range(len(T)):
        for k in range(3):
            near = around[inv[f * 3 + k]]; use = np.unique(np.round(unit[[g for g in near if unit[g] @ unit[f] > cos]], 3), axis=0); n = use.sum(0); N[f, k] = n / max(np.linalg.norm(n), 1e-12)
    return T, M, N, unit


def corners(pc, T, M, N, at):
    """Vertices (position, normal, texture coordinates) and two lists of triangles: what is on the arm's own texture (at: its corners there), and the drone's skin."""
    verts, index, seen = [], [[], []], {}; where = getattr(pc, "skin", lambda v: v)
    for f in range(len(T)):
        for k in range(3):
            uv = paint(where(T[f, k]), where(T[f].mean(0))) if M[f] == SKIN else at[f, k]; v = tuple(np.round([*T[f, k], *N[f, k], *uv], 5)); i = seen.get(v)
            if i is None: i = seen[v] = len(verts); verts.append(v)
            index[int(M[f] == SKIN)].append(i)
    assert len(verts) < 65536; return np.array(verts, np.float32), index


def write(done, path):
    with open(path, "wb") as f:
        f.write(struct.pack("<i", len(done)))
        for name, (v, index) in done.items():
            b = name.encode(); f.write(struct.pack("<B", len(b)) + b + struct.pack("<i", len(v)) + v.astype("<f4").tobytes())
            for t in index: f.write(struct.pack("<i", len(t)) + np.array(t, "<u2").tobytes())


if __name__ == "__main__":
    sys.path.insert(0, str(Path(__file__).parent)); import arm_skin
    made = {n: f() for n, f in PIECES.items()}; src = Path(__file__).resolve().parent.parent / "src"; done = arm_skin.dress(made, src); write(done, src / "arm.bin")
    for n, (v, i) in done.items(): print(f"{n:12} {len(v):6} vertices {sum(map(len, i)) // 3:6} triangles, {v[:, :3].min(0).round(3)} to {v[:, :3].max(0).round(3)}")
    print("arm.bin", (src / "arm.bin").stat().st_size // 1024, "KB")
    for s in (-1, 1): at, t = hinge_line(s); print("door hinge", at.round(4), "slope", round(float(np.degrees(t)), 2), "degrees")
    if len(sys.argv) > 2: import arm_preview; arm_preview.draw(done, sys.argv[2])
