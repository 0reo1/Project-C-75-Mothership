"""Builds the wing pod's model: src/pod.bin, embedded in the plugin, and pod_shape.npz, its painted skin, for pod_skin.py. Metres, Unity's axes (left-handed:
x right, y up, z ahead), in the pod's own frame: the pylon meets it at the origin.

  python tools/pod_model.py            writes both (then run pod_skin.py)
  python tools/pod_model.py preview f  also draws it to the picture f

Slab sides and well rounded edges, drawn as tight round the folded Hammerhead as it goes: 3.2 m wide and 2.5 m high where the drone's folded wings and
canards are, a long rounded nose ahead of it and a tail that closes behind its wings. Everything below the middle of the sides from frame to frame is
the two doors, hinged there and split along the belly; their ends run aslant. Inside is a thin shell with frames, stringers and hinges, sized round the folded Hammerhead (check() measures what is left between them).
"""
import struct, sys
from pathlib import Path
import numpy as np

SRC = Path(__file__).resolve().parent.parent / "src"
CHINE, WIDE, NOSE, TAIL = -1.30, 1.615, 6.55, -6.30            # the middle of the sides, half the width, the tips
FRONT, BACK = 3.55, -2.35                                       # between these it is as wide as it gets
SHELL, RIB = .055, .032                                         # the skin's thickness, how far a frame stands in
HINGE = (1.595, -1.315)                                         # x, y of the doors' hinge line
DOOR_FRONT, DOOR_BACK = ((WIDE, 3.98), (0., 4.98)), ((WIDE, -2.75), (0., -4.85))      # the doors' ends: x, z at the chine and in the middle
UPPER = [(1., 0.), (.995, .40), (.975, .80), (.955, .98), (.925, 1.08), (.875, 1.155), (.79, 1.205), (.66, 1.232), (.45, 1.248), (0., 1.255)]     # half a section over the chine, and under it: part of the half width, metres up
LOWER = [(1., 0.), (.998, -.35), (.988, -.78), (.965, -.92), (.92, -1.05), (.85, -1.145), (.74, -1.21), (.58, -1.245), (.35, -1.26), (0., -1.265)]


def ease(t): t = np.clip(t, 0, 1); return t * t * (3 - 2 * t)


def width(z):
    """Half the width: rounded to the nose, slimmer to the tail."""
    f, r = np.clip((z - FRONT) / (NOSE - FRONT), 0, 1), np.clip((BACK - z) / (BACK - TAIL), 0, 1); return WIDE * np.where(z > 0, (1 - f ** 1.9) ** .74, (1 - r ** 1.55) ** .92)


def high(z, upper):
    """How much of the middle's height there is: over the arm's hinge the back starts down to the nose; behind the wings it falls to the tail."""
    if upper: f, r = np.clip((z - 1.15) / (NOSE - 1.15), 0, 1), np.clip((-2.15 - z) / (-2.15 - TAIL), 0, 1); return np.where(z > 0, (1 - f ** 2.15) ** .74, (1 - r ** 1.35) ** .95)
    f, r = np.clip((z - 3.55) / (NOSE - 3.55), 0, 1), np.clip((-3.0 - z) / (-3.0 - TAIL), 0, 1); return np.where(z > 0, (1 - f ** 1.8) ** .72, (1 - r ** 1.75) ** .95)


def section(z, upper, shell=0.):
    """Half a section at z: points x, y from the chine to the middle; the inner face of a shell that thick."""
    w, k = float(width(z)), float(high(z, upper)); s = 1 if upper else -1; q = [(a * max(w - shell * 1.02, .001), CHINE + s * max(abs(b) * k - (shell if b else 0), 0)) for a, b in (UPPER if upper else LOWER)]; return np.array(q)


def fine(q, step=.24):
    out = []
    for a, b in zip(q, q[1:]): n = max(int(np.ceil(np.linalg.norm(b - a) / step)), 1); out += [a + (b - a) * i / n for i in range(n)]
    return np.array(out + [q[-1]])


class Mesh:
    def __init__(self): self.t, self.m = [], []
    def tri(self, a, b, c, m, side=1):
        t = np.array([a, b, c], float)
        if np.linalg.norm(np.cross(t[1] - t[0], t[2] - t[0])) > 1e-9: self.t.append(t if side > 0 else t[::-1]); self.m.append(m)
    def quad(self, a, b, c, d, m, side=1): self.tri(a, b, c, m, side); self.tri(a, c, d, m, side)
    def box(self, c, x, y, z, m=1):
        """A box: its middle and three half edges."""
        c, x, y, z = (np.array(v, float) for v in (c, x, y, z))
        if np.dot(np.cross(x, y), z) < 0: z = -z
        for a, b, n in ((x, y, z), (y, z, x), (z, x, y)):
            for s in (1, -1): self.quad(c + s * n - a - b, c + s * n - a + b, c + s * n + a + b, c + s * n + a - b, m, -s)
    def rod(self, a, b, r, m=1, seg=10):
        a, b = np.array(a, float), np.array(b, float); d = (b - a) / np.linalg.norm(b - a); u = np.cross(d, [0, 1, 0] if abs(d[1]) < .9 else [1, 0, 0]); u /= np.linalg.norm(u); v = np.cross(d, u); p = [r * (np.cos(t) * u + np.sin(t) * v) for t in np.arange(seg) * 2 * np.pi / seg]
        for i in range(seg): j = (i + 1) % seg; self.quad(a + p[i], a + p[j], b + p[j], b + p[i], m, -1); self.tri(a, a + p[j], a + p[i], m, -1); self.tri(b, b + p[i], b + p[j], m, -1)


def stations(shell=0., lo=TAIL, hi=NOSE, step=.3):
    """Where sections are cut: closer together where it tapers."""
    z = np.unique(np.concatenate([np.linspace(BACK, FRONT, int((FRONT - BACK) / step) + 1), FRONT + (NOSE - FRONT) * np.sin(np.linspace(0, 1, 22) * np.pi / 2), BACK + (TAIL - BACK) * np.sin(np.linspace(0, 1, 20) * np.pi / 2), np.linspace(BACK, FRONT, 27)])); z = z[(z >= lo - 1e-9) & (z <= hi + 1e-9)]
    return np.unique(np.concatenate([[lo], z[(z > lo + .03) & (z < hi - .03)], [hi]]))


def surface(mesh, upper, m, shell=0., lo=TAIL, hi=NOSE, step=.24, keep=None):
    """One of the two surfaces; seen from outside, or from inside if it is a shell's inner face."""
    zs = stations(shell, lo, hi); face = (1 if upper else -1) * (-1 if shell else 1); mid = fine(section(0., upper, shell), step); par = []
    base = section(0., upper, shell)
    for p in mid:                                               # every column keeps its place along the section
        d = [np.linalg.norm(b - a) for a, b in zip(base, base[1:])]; best = min(range(len(d)), key=lambda i: abs(np.linalg.norm(p - base[i]) + np.linalg.norm(p - base[i + 1]) - d[i])); par.append((best, np.linalg.norm(p - base[best]) / d[best]))
    rows = []
    for z in zs: s = section(z, upper, shell); rows.append([np.array([*(s[i] + (s[i + 1] - s[i]) * f), z]) for i, f in par])
    for r0, r1 in zip(rows, rows[1:]):
        for i in range(len(par) - 1):
            for s in (1, -1): f = lambda p: p * [s, 1, 1]; mesh.quad(f(r0[i]), f(r1[i]), f(r1[i + 1]), f(r0[i + 1]), m, -face * s)


def smooth_normals(T, crease=34):
    fn = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); area = np.linalg.norm(fn, axis=1); unit = fn / area[:, None]; key = np.round(T.reshape(-1, 3) * 2e4).astype(np.int64); _, inv = np.unique(key, axis=0, return_inverse=True); inv = inv.reshape(-1); around = {}
    for c, v in enumerate(inv): around.setdefault(v, []).append(c // 3)
    N = np.zeros_like(T); cos = np.cos(np.radians(crease))
    for f in range(len(T)):
        for k in range(3): g = [i for i in around[inv[f * 3 + k]] if unit[i] @ unit[f] > cos]; n = (unit[g] * area[g][:, None]).sum(0); N[f, k] = n / np.linalg.norm(n)
    return N


def split(T, N, line):
    """Triangles cut along a line in plan (two points x, z, mirrored by |x|): those ahead of it, and those behind."""
    (x0, z0), (x1, z1) = line; h = lambda p: p[2] - (z0 + (abs(p[0]) - x0) * (z1 - z0) / (x1 - x0)); ahead, behind = [], []
    for t, n in zip(T, N):
        d = np.array([h(p) for p in t]); d[abs(d) < 1e-6] = 0
        for out, s in ((ahead, 1), (behind, -1)):
            poly = []
            for i in range(3):
                j = (i + 1) % 3
                if d[i] * s >= 0: poly.append((t[i], n[i]))
                if d[i] * d[j] < 0: f = d[i] / (d[i] - d[j]); q = n[i] + (n[j] - n[i]) * f; poly.append((t[i] + (t[j] - t[i]) * f, q / np.linalg.norm(q)))
            for i in range(1, len(poly) - 1):
                a, b, c = poly[0], poly[i], poly[i + 1]
                if np.linalg.norm(np.cross(b[0] - a[0], c[0] - a[0])) > 1e-8: out.append((np.array([a[0], b[0], c[0]]), np.array([a[1], b[1], c[1]])))
    return [(np.array([a for a, _ in o]).reshape(-1, 3, 3), np.array([b for _, b in o]).reshape(-1, 3, 3)) for o in (ahead, behind)]


def low(x, z, shell=0.):
    """The belly's height at x, z."""
    q = section(z, False, shell); return float(np.interp(-abs(x), -q[:, 0], q[:, 1]))


def end_line(line, n=14):
    """Points along a door's slanting end, from the chine to the middle (x, z)."""
    (x0, z0), (x1, z1) = line; marks = [WIDE * a for a, _ in LOWER] + list(np.linspace(0, WIDE, n)); return [(x, z0 + (x - x0) * (z1 - z0) / (x1 - x0)) for x in sorted(set(np.round(marks, 4)), reverse=True)]


def build():
    out = Mesh(); surface(out, True, 0); surface(out, False, 0); T = np.array(out.t); N = smooth_normals(T); below = T[:, :, 1].mean(1) < CHINE - 1e-6
    ahead, rest = split(T[below], N[below], DOOR_FRONT); door, behind = split(*rest, DOOR_BACK); skin = [(np.concatenate([T[~below], ahead[0], behind[0]]), np.concatenate([N[~below], ahead[1], behind[1]]))]
    for s in (-1, 1): k = door[0][:, :, 0].mean(1) * s > 0; skin.append((door[0][k], door[1][k]))

    # ---------- the hull inside ----------
    hull = Mesh(); lo, hi = DOOR_BACK[1][1] - .12, DOOR_FRONT[1][1] + .12; surface(hull, True, 1, SHELL, lo, hi, .2)
    for z, s in ((hi, 1), (lo, -1)):                                                     # bulkheads
        for up in (True, False):
            q = fine(section(z, up, SHELL), .2)
            for a, b in zip(q, q[1:]):
                for m in (1, -1): f = lambda p: (p[0] * m, p[1], z); hull.quad(f(a), f(b), (0, b[1], z), (0, a[1], z), 1, (-1 if up else 1) * s * m)
    for line, s in ((DOOR_FRONT, 1), (DOOR_BACK, -1)):                                   # the frame the doors shut against, and the floor beyond it
        pts = end_line(line); z = hi if s > 0 else lo
        for (x0, z0), (x1, z1) in zip(pts, pts[1:]):
            for m in (1, -1):
                f = lambda x, z_, sh: np.array([x * m, low(min(x, float(width(z_))), z_, sh), z_]); hull.quad(f(x0, z0, 0.), f(x1, z1, 0.), f(x1, z1, SHELL + .03), f(x0, z0, SHELL + .03), 1, -m * s); a, b = f(x0, z0, SHELL + .03), f(x1, z1, SHELL + .03)
                hull.quad(a, b, f(min(x1, float(width(z))), z, SHELL), f(min(x0, float(width(z))), z, SHELL), 1, m * s)
    def frame(z, deep, thick, m=1):
        """A frame over the bay: a strip standing in from the shell, chine to chine."""
        a, b = section(z, True, SHELL), section(z, True, SHELL + deep); a, b = np.vstack([a, a[::-1][1:] * [-1, 1]]), np.vstack([b, b[::-1][1:] * [-1, 1]]); b[0][1] = b[-1][1] = a[0][1]
        for i in range(len(a) - 1):
            p, q, u, v = (np.array([*k, 0.]) for k in (a[i], a[i + 1], b[i], b[i + 1])); d = np.array([0, 0, thick / 2]); hull.quad(u - d, u + d, v + d, v - d, m, -1); hull.quad(p + d, q + d, v + d, u + d, m, -1); hull.quad(p - d, q - d, v - d, u - d, m, 1)
        for t in hull.t[-(len(a) - 1) * 6:]: t[:, 2] += z
    for z in np.arange(-4.35, 4.6, .74): frame(z, RIB, .05)
    top = section(0., True, SHELL)[-1][1]
    for x, y in ((1.0, top - .014), (.52, top - .004)):                                            # stringers under the roof and along the walls
        for m in (1, -1): hull.box((x * m, y - .012, -.35), (.022, 0, 0), (0, .012, 0), (0, 0, 1.0))
    for m in (1, -1):                                                                    # the longeron the doors hang on, its hinge brackets, a hydraulic line, the doors' jacks
        hull.box((m * (HINGE[0] - .062), HINGE[1] + .055, .55), (.022, 0, 0), (0, .035, 0), (0, 0, 3.12)); hull.rod((m * 1.47, -1.02, .3), (m * 1.47, -1.02, 2.9), .014)
        for z in np.arange(-2.4, 3.6, 1.0): hull.box((m * (HINGE[0] - .04), HINGE[1] + .01, z), (.040, 0, 0), (0, .038, 0), (0, 0, .045)); hull.rod((m * (HINGE[0] - .02), HINGE[1], z - .09), (m * (HINGE[0] - .02), HINGE[1], z + .09), .020)
        for z in (1.1, 2.1): hull.rod((m * 1.44, -.62, z), (m * 1.475, -1.12, z), .028); hull.rod((m * 1.473, -1.08, z), (m * 1.505, -1.30, z), .016)

    # ---------- the doors inside ----------
    doors = []
    for s in (-1, 1):
        d = Mesh(); gap = .004; inner = Mesh(); surface(inner, False, 1, SHELL, -5.2, 5.4, .2); I = np.array(inner.t); I = I[I[:, :, 0].mean(1) * s > 0]; NI = smooth_normals(I); _, r = split(I, NI, DOOR_FRONT); r, _ = split(*r, DOOR_BACK)
        # rims: along both ends, the middle, the hinge
        for line, e in ((DOOR_FRONT, 1), (DOOR_BACK, -1)):
            pts = end_line(line)
            for (x0, z0), (x1, z1) in zip(pts, pts[1:]): f = lambda x, z_, sh: np.array([x * s, low(min(x, float(width(z_))), z_, sh), z_]); d.quad(f(x0, z0, 0.), f(x1, z1, 0.), f(x1, z1, SHELL), f(x0, z0, SHELL), 1, s * e)
        zs = [DOOR_BACK[1][1], *[z for z in stations() if DOOR_BACK[1][1] + .02 < z < DOOR_FRONT[1][1] - .02], DOOR_FRONT[1][1]]
        for z0, z1 in zip(zs, zs[1:]): d.quad((gap * s, low(0, z0), z0), (gap * s, low(0, z1), z1), (gap * s, low(0, z1, SHELL), z1), (gap * s, low(0, z0, SHELL), z0), 1, s)
        ends = lambda x: (DOOR_BACK[0][1] + (x - WIDE) * (DOOR_BACK[1][1] - DOOR_BACK[0][1]) / -WIDE, DOOR_FRONT[0][1] + (x - WIDE) * (DOOR_FRONT[1][1] - DOOR_FRONT[0][1]) / -WIDE)
        a, b = ends(WIDE - SHELL); zz = [z for z in stations() if a < z < b]; zz = [a, *zz, b]
        for z0, z1 in zip(zz, zz[1:]): d.quad((s * WIDE, CHINE, z0), (s * WIDE, CHINE, z1), (s * (WIDE - SHELL), CHINE, z1), (s * (WIDE - SHELL), CHINE, z0), 1, -s)
        for z in np.arange(-3.0, 3.95, .74):                                             # frames, hinge arms, stringers
            q0, q1 = fine(section(z, False, SHELL), .4), section(z, False, SHELL + RIB); q0 = section(z, False, SHELL)
            for i in range(len(q0) - 1):
                p, q, u, v = (np.array([k[0] * s, k[1], z]) for k in (q0[i], q0[i + 1], q1[i], q1[i + 1])); t = np.array([0, 0, .025]); d.quad(u - t, u + t, v + t, v - t, 1, s); d.quad(p + t, q + t, v + t, u + t, 1, s); d.quad(p - t, q - t, v - t, u - t, 1, -s)
        for x in (.42, .98): d.box((s * x, low(x, 0., SHELL) + .012, .6), (.018, 0, 0), (0, .012, 0), (0, 0, 2.9))
        d.box((s * 1.535, -1.62, .5), (.010, 0, 0), (0, .020, 0), (0, 0, 2.9))
        for z in np.arange(-2.4, 3.6, 1.0): d.box((s * 1.535, -1.42, z), (.016, 0, 0), (0, .09, 0), (0, 0, .030))
        doors.append((np.concatenate([r[0], np.array(d.t)]), np.concatenate([r[1], smooth_normals(np.array(d.t))])))
    inside = [(np.array(hull.t), smooth_normals(np.array(hull.t))), *doors]
    return dict(zip(("hull", "door_l", "door_r"), zip(skin, inside)))


def shaded(parts):
    """How light each corner of the inside is: what it sees past everything else, doors open and shut half and half."""
    from arm_skin import shade
    shut = np.concatenate([t for p in parts.values() for t in (p[0][0], p[1][0])]); hull = np.concatenate([parts["hull"][0][0], parts["hull"][1][0]]); out = {}
    for n, (_, (T, N)) in parts.items():
        P, M = (T + (T.mean(1, keepdims=True) - T) * .04).reshape(-1, 3).astype(np.float32), N.reshape(-1, 3).astype(np.float32); own = hull if n == "hull" else np.concatenate([parts[n][0][0], T]); out[n] = np.clip(.18 + .95 * shade(P, M, own, np.random.default_rng(1), 48), 0, 1).reshape(-1, 3)
    return out


def write(parts, light):
    with open(SRC / "pod.bin", "wb") as f:
        f.write(struct.pack("<i", len(parts)))
        for n, (skin, inside) in parts.items():
            off = np.zeros(3) if n == "hull" else np.array([HINGE[0] * (-1 if n == "door_l" else 1), HINGE[1], 0.]); verts, seen, lists = [], {}, ([], [])
            for k, (T, N) in enumerate((skin, inside)):
                fn = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); ax = np.abs(fn).argmax(1)
                for t in range(len(T)):
                    for c in range(3):
                        p = T[t, c]; uv = (0, 0) if k == 0 else {0: (p[2], p[1]), 1: (p[2], p[0]), 2: (p[0], p[1])}[ax[t]]; v = tuple(np.round([*(p - off), *N[t, c], uv[0] / 3.2, uv[1] / 1.6, 1. if k == 0 else light[n][t, c]], 4)); i = seen.setdefault((k, v), len(verts))
                        if i == len(verts): verts.append(v)
                        lists[k].append(i)
            assert len(verts) < 65536; b = n.encode(); f.write(struct.pack("<B", len(b)) + b + struct.pack("<fff", *off) + struct.pack("<i", len(verts)) + np.array(verts, "<f4").tobytes())
            for l in lists: f.write(struct.pack("<i", len(l)) + np.array(l, "<u2").tobytes())
            print(f"{n:7} {len(verts):6} vertices, {len(lists[0]) // 3} painted and {len(lists[1]) // 3} inner triangles")
    np.savez_compressed(Path(__file__).resolve().parent / "pod_shape.npz", p=np.concatenate([p[0][0] for p in parts.values()]).astype(np.float32), n=np.concatenate([p[0][1] for p in parts.values()]).astype(np.float32), door=np.concatenate([np.full(len(p[0][0]), i) for i, p in enumerate(parts.values())]).astype(np.int8))


if __name__ == "__main__":
    sys.path.insert(0, str(Path(__file__).parent)); parts = build(); write(parts, shaded(parts)); P = np.concatenate([p[0][0].reshape(-1, 3) for p in parts.values()]); print("size", P.min(0).round(2), P.max(0).round(2), (SRC / "pod.bin").stat().st_size // 1024, "KB")
