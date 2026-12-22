"""How near a drone comes to the doors and the walls while the arm draws it in, swinging. Uses what the self-test wrote down:
the real shapes (shapes_pod.bin, shapes_bay.bin) and how the drones hung all the way in (track_pod.txt, track_bay.txt).

  python tools/clearance.py <game>/BepInEx/MercatorStealthPods-selftest [more]     more: that many times the swing (default 1)
"""
import struct, sys
from pathlib import Path
import numpy as np

CELL, REACH = .03, 14                                               # metres; how many cells far it looks


def read(path):
    raw = path.read_bytes(); at = 16; head = struct.unpack("<4f", raw[:16]); out = []
    while True:
        kind, = struct.unpack_from("<i", raw, at); at += 4
        if kind == 0: return head, out
        n = raw[at]; at += 1; name = raw[at:at + n].decode(); at += n; v, t = struct.unpack_from("<2i", raw, at); at += 8
        p = np.frombuffer(raw, "<f4", v * 3, at).reshape(-1, 3); at += 12 * v; f = np.frombuffer(raw, "<i4", t, at).reshape(-1, 3); at += 4 * t; out.append((kind, name, p[f]))


def points(tri, step):
    """Points all over the triangles, no further apart than `step`."""
    out = []; long = np.linalg.norm(tri - np.roll(tri, 1, 1), axis=2).max(1); n = np.clip(np.ceil(long / step), 1, 200).astype(int)
    for k in np.unique(n):
        t = tri[n == k]; i, j = np.meshgrid(np.arange(k + 1), np.arange(k + 1), indexing="ij"); keep = i + j <= k; a, b = i[keep] / k, j[keep] / k
        out.append((t[:, None, 0] * (1 - a - b)[None, :, None] + t[:, None, 1] * a[None, :, None] + t[:, None, 2] * b[None, :, None]).reshape(-1, 3))
    return np.concatenate(out)


def turned(tilt):                                                   # Unity's Euler(x, y, z): z first, then x, then y; as columns
    x, y, z = np.radians(tilt); cx, sx, cy, sy, cz, sz = np.cos(x), np.sin(x), np.cos(y), np.sin(y), np.cos(z), np.sin(z)
    return np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]]) @ np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]]) @ np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])


def room(door, drone, side, cell=.04):
    """Sideways from the drone to the inner face of an open bay door (side -1: the left one), at the same height and length. Less than nothing: it is in it."""
    def nearest(p, outwards):                                       # in each cell, the point furthest that way
        k = np.floor(p[:, 1] / cell).astype(int) * 100000 + np.floor(p[:, 2] / cell).astype(int); o = np.argsort(p[:, 0] * -outwards); k, i = np.unique(k[o], return_index=True); return dict(zip(k, p[o][i, 0] * outwards))
    face, skin = nearest(door, -side), nearest(drone, side)         # both as distances outwards; the face's is negative
    gaps = [-face[k] - skin[k] for k in face if k in skin and -face[k] > 1]
    return min(gaps) if gaps else np.inf


def main(folder, more):
    for kind in ("pod", "bay"):
        shapes, track = folder / f"shapes_{kind}.bin", folder / f"track_{kind}.txt"
        if not shapes.exists() or not track.exists(): print(kind, "not there"); continue
        (depth, gy, gz, up), parts = read(shapes); drone = points(np.concatenate([t for k, _, t in parts if k == 1]), .06); drone = np.unique((drone / .03).round(), axis=0) * .03
        lo, hi = drone.min(0) - [.8, 1., .8], drone.max(0) + [.8, depth + 1, .8]; size = np.ceil((hi - lo) / CELL).astype(int)
        far = np.full(size, 1e6, np.float32); names = []; samples = []
        for k, name, t in parts:
            if k != 2 or name.startswith('UCAV1_'): continue               # (the drone in the bay next door)
            t = t[((t.max(1) > lo) & (t.min(1) < hi)).all(1)]
            if not len(t): continue
            q = points(t, CELL * .8); i = np.floor((q - lo) / CELL).astype(int); i = i[((i >= 0) & (i < size)).all(1)]
            if len(i): far[tuple(i.T)] = 0; names.append(name); samples.append((name, q[((q > lo) & (q < hi)).all(1)]))
        for ax in range(3):                                         # distance to the nearest, axis by axis
            src, best = far, far.copy()
            for d in range(1, REACH + 1):
                a, b = [slice(None)] * 3, [slice(None)] * 3; a[ax], b[ax] = slice(d, None), slice(None, -d); a, b = tuple(a), tuple(b)
                np.minimum(best[a], src[b] + d * d, out=best[a]); np.minimum(best[b], src[a] + d * d, out=best[b])
            far = best
        grip = np.array([0, gy + up, gz]); rows = np.loadtxt(track); rows = rows[rows[:, 0] < depth]; swung, still = [], []
        def near(R, off):
            q = (drone - grip) @ R.T + grip + off; i = np.clip(np.floor((q - lo) / CELL).astype(int), 0, size - 1); d = far[tuple(i.T)]; k = int(np.argmin(d)); return np.sqrt(d[k]) * CELL, q[k]
        for r in rows[::2]:
            rise = np.array([0, depth - r[0], 0]); swung.append(near(turned(r[4:7] * more), rise + r[1:4] * more)); still.append(near(np.eye(3), rise))
        swung_, still_ = np.array([d for d, _ in swung]), np.array([d for d, _ in still]); z = rows[::2, 0]
        print(f"{kind}: {len(drone)} points, against {', '.join(sorted(set(names)))[:200]}")
        for a, b in ((4, 9), (3, 4), (2.5, 3), (2, 2.5), (1.5, 2), (1, 1.5), (.5, 1), (0, .5)):
            m = (z >= a) & (z < b)
            if m.any(): j = np.flatnonzero(m)[np.argmin(swung_[m])]; print(f"  {a:3} to {b:3} m down: {swung_[m].min():.2f} m swinging, {still_[m].min():.2f} m if it hung still; nearest at {swung[j][1].round(2)}, tilted {rows[::2][j, 4:7]}, off {rows[::2][j, 1:4]}, " + "; ".join(f"{n} {d * 100:.1f} cm" for d, n in sorted((np.linalg.norm(q - swung[j][1], axis=1).min(), n) for n, q in samples)[:2]))

        doors = [(n, points(t, .02), np.sign(t.mean((0, 1))[0])) for k, n, t in parts if k == 2 and n.endswith(("weaponDoor_RLL", "weaponDoor_RL"))]
        if doors:
            some = rows[::6]; gaps = [min((room(q, (drone - grip) @ turned(r[4:7] * more).T + grip + np.array([0, depth - r[0], 0]) + r[1:4] * more, side), n) for n, q, side in doors) for r in some]
            for r, (g, n) in zip(some, gaps):
                if g < .03: print(f"  {r[0]:.2f} m down: {g * 100:.1f} cm between the drone and {n}")
            print(f"  least room between the drone and the open doors: {min(gaps)[0] * 100:.1f} cm")


if __name__ == "__main__": main(Path(sys.argv[1]), float(sys.argv[2]) if len(sys.argv) > 2 else 1.)
