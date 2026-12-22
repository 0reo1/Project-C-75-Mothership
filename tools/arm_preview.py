"""Draws the arm's pieces put together, to look at the model without starting the game."""
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import numpy as np
from PIL import Image
import arm_model as A

DRONE = np.array([.33, .33, .34])                                   # its skin, plain here
_tex = {}


def texture(name):
    """The arm's own pictures, first row at the bottom."""
    if name not in _tex: _tex[name] = np.asarray(Image.open(Path(__file__).resolve().parent.parent / "src" / f"arm_{name}.jpg").convert("RGB"), np.float32)[::-1] / 255
    return _tex[name]


def look(name, uv, step=1.):
    t = texture(name); n = max(int(step), 1); n = min(n, 8); out = 0                          # over the pixels one of the screen covers
    for i in range(n):
        for j in range(n): out = out + t[np.clip((uv[:, 1] * t.shape[0] + (i - (n - 1) / 2) * step / n).astype(int), 0, t.shape[0] - 1), np.clip((uv[:, 0] * t.shape[1] + (j - (n - 1) / 2) * step / n).astype(int), 0, t.shape[1] - 1)]
    return out / (n * n)
GRIP_Y, GRIP_Z = 1.25 + A.HINGE[1] + A.BAIL_HIGH, A.HINGE[2]        # the grab point's bar on the stowed drone, in the hardpoint's frame


def turn(z, up):                                                    # rows: right, up, ahead (left-handed)
    z = np.array(z, float) / np.linalg.norm(z); x = np.cross(up, z); x /= np.linalg.norm(x); return np.array([x, np.cross(z, x), z])


def assembled(down, open_=0., above=0.):
    """(piece, rotation rows, origin): the grab point's bar `down` metres below its place in the bay, the clamp `above` it, its jaws open_ (0..1)."""
    grip = np.array([0, GRIP_Y - down + above, GRIP_Z]); piv = np.array([0, *A.PIVOT]); end = grip + [0, A.HEAD, 0]; d = end - piv; L = np.linalg.norm(d); d /= L; R = turn(d, [0, 1, .0001])
    k = np.clip((L - 3.90) / (6.54 - 3.90), 0, 1); out = [("beam", np.eye(3), np.zeros(3)), ("boom", R, piv), ("stage", R, piv + d * (.3 + 2.3 * k)), ("wrist", R, end), ("head", np.eye(3), grip)]
    t = np.radians(-52 * open_); swing = np.array([[1, 0, 0], [0, np.cos(t), np.sin(t)], [0, -np.sin(t), np.cos(t)]])      # rows: Unity's Euler(-52 open, 0, 0)
    for half in (np.eye(3), np.diag([-1., 1, -1])):
        pin = np.array([0, *A.JAW]); at = pin + (np.array([0, *A.JACK_AT]) - pin) @ swing; top = np.array([0, *A.JACK_TOP]); r = turn(at - top, [1, 0, 0])
        r = np.array([np.cross(r[1], r[2]), r[1], r[2]]); r = np.array([[1, 0, 0], np.cross(r[2], [1, 0, 0]), r[2]])
        out += [("jaw", swing @ half, grip + pin @ half), ("jack", r @ half, grip + top @ half), ("jackrod", r @ half, grip + at @ half)]
    for s in (-1, 1):
        top = np.array([s * A.RAM_X, *A.RAM_TOP]); bot = piv + d * A.RAM_AT + [s * A.RAM_X, 0, 0]; r = turn(bot - top, [0, 1, 0]); out += [("barrel", r, top), ("rod", r, bot)]
    return out + grab(1., np.array([0, GRIP_Y - A.BAIL_HIGH - down, GRIP_Z]))


def grab(up, h):
    """The grab point at h, as GrabPoint.cs poses it: 0 shut .. 1 up."""
    s = lambda t: np.clip(t, 0, 1) ** 2 * (3 - 2 * np.clip(t, 0, 1)); x = lambda t: np.array([[1, 0, 0], [0, np.cos(t), np.sin(t)], [0, -np.sin(t), np.cos(t)]]); z = lambda t: np.array([[np.cos(t), np.sin(t), 0], [-np.sin(t), np.cos(t), 0], [0, 0, 1]])
    out = [("grab_fairing", np.eye(3), h), ("grab_mast", x(np.radians(-90 * (1 - s((up - .3) / .7)))), h)]
    for side, name in ((-1, "grab_door_l"), (1, "grab_door_r")): at, slope = A.hinge_line(side); out.append((name, z(np.radians(-side * 104 * s(up / .4))) @ x(-slope), h + at))
    return out


def draw_grab(done, out):
    """The grab point on the drone's back: shut, opening, up; from the side, from behind, from ahead."""
    P = A.BACK["p"].reshape(-1, 3); T = P.reshape(-1, 3, 3); n = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); n /= np.linalg.norm(n, axis=1)[:, None] + 1e-12
    skin = np.concatenate([P, np.repeat(n, 3, 0), P[:, :2]], 1); done = dict(done, back=(skin, [[], list(range(len(P)))])); W = Image.new("RGB", (1800, 1920))
    for i, up in enumerate((0., .5, 1.)):
        parts = [("back", np.eye(3), np.zeros(3))] + grab(up, A.HINGE)
        for k, e in enumerate(((.95, .6, .75), (-.7, .55, -1.1))): W.paste(shot(done, parts, A.HINGE + e, A.HINGE + [0, .15, -.1], 44), (900 * k, 640 * i))
    W.save(out)


def shot(done, parts, eye, at, fov, w=900, h=640, ground=None):
    eye, at = np.array(eye, float), np.array(at, float); C = turn(at - eye, [0, 1, 0]); f = h / 2 / np.tan(np.radians(fov / 2)); img = np.zeros((h, w, 3)) + np.linspace(.30, .16, h)[:, None, None] * [.8, 1, 1.25]; zb = np.full((h, w), 1e9)
    sun = np.array([-.45, .75, -.5]); sun /= np.linalg.norm(sun); fill = np.array([.6, -.5, -.6]); fill /= np.linalg.norm(fill)
    for name, R, o in parts:
        v, index = done[name]; P = v[:, :3] @ R + o; N = v[:, 3:6] @ R; Q = (P - eye) @ C.T; s = np.stack([w / 2 + f * Q[:, 0] / Q[:, 2], h / 2 - f * Q[:, 1] / Q[:, 2]], 1)
        for m, idx in enumerate(index):
            for t in np.array(idx, int).reshape(-1, 3):
                z = Q[t, 2]
                if z.min() < .05: continue
                a, b, c = s[t]; area = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
                if area <= 0: continue                                # only faces turned to the eye, as the game draws them
                x0, x1 = max(int(min(a[0], b[0], c[0])), 0), min(int(max(a[0], b[0], c[0])) + 2, w); y0, y1 = max(int(min(a[1], b[1], c[1])), 0), min(int(max(a[1], b[1], c[1])) + 2, h)
                if x0 >= x1 or y0 >= y1: continue
                X, Y = np.meshgrid(np.arange(x0, x1) + .5, np.arange(y0, y1) + .5); l2 = ((X - a[0]) * (c[1] - a[1]) - (Y - a[1]) * (c[0] - a[0])) / area; l3 = ((b[0] - a[0]) * (Y - a[1]) - (b[1] - a[1]) * (X - a[0])) / area; l1 = 1 - l2 - l3
                far = l1 / z[0] + l2 / z[1] + l3 / z[2]; D = 1 / np.where(far > 1e-6, far, 1e-6); k = (l1 >= 0) & (l2 >= 0) & (l3 >= 0) & (D < zb[y0:y1, x0:x1])
                if not k.any(): continue
                k1, k2, k3 = (l1 / z[0] * D)[k], (l2 / z[1] * D)[k], (l3 / z[2] * D)[k]; n = k1[:, None] * N[t[0]] + k2[:, None] * N[t[1]] + k3[:, None] * N[t[2]]; n /= np.linalg.norm(n, axis=1)[:, None] + 1e-9; view = eye - P[t].mean(0); view /= np.linalg.norm(view)
                if m == 0:
                    uv = k1[:, None] * v[t[0], 6:8] + k2[:, None] * v[t[1], 6:8] + k3[:, None] * v[t[2], 6:8]; e, g = v[t[1], 6:8] - v[t[0], 6:8], v[t[2], 6:8] - v[t[0], 6:8]; step = np.sqrt(abs(e[0] * g[1] - e[1] * g[0]) * 2048 ** 2 / area)
                    col, sur, bump = look("base", uv, step) ** 2.2, look("surface", uv, step), look("normal", uv, step); metal, gloss, shade = sur[:, 0:1], sur[:, 1:2], bump[:, 2:3]
                    E1, E2 = P[t[1]] - P[t[0]], P[t[2]] - P[t[0]]; q = e[0] * g[1] - e[1] * g[0]
                    if abs(q) > 1e-14: T, B = (E1 * g[1] - E2 * e[1]) / q, (E2 * e[0] - E1 * g[0]) / q; T /= np.linalg.norm(T) + 1e-9; B /= np.linalg.norm(B) + 1e-9; n = n + (bump[:, 0:1] * 2 - 1) * T + (bump[:, 1:2] * 2 - 1) * B; n /= np.linalg.norm(n, axis=1)[:, None]
                else: col, metal, gloss, shade = np.tile(DRONE ** 2.2, (len(n), 1)), 0., .35, 1.
                half = sun + view; half /= np.linalg.norm(half); up = (2 * (n @ view)[:, None] * n - view)[:, 1:2]; lit = (.34 + .16 * n[:, 1:2]) * shade + 1.5 * np.clip(n @ sun, 0, 1)[:, None] + .16 * np.clip(n @ fill, 0, 1)[:, None]
                sky = np.where(up > 0, .55 + .45 * up, .30 + .25 * (1 + up)) * shade; rim = (1 - np.clip(n @ view, 0, 1))[:, None] ** 5; f0 = .04 + (col - .04) * metal
                img[y0:y1, x0:x1][k] = col * (1 - metal) * lit * .8 + (f0 + (1 - f0) * rim * gloss) * sky * (.35 + .75 * gloss) + f0 * np.clip(n @ half, 0, 1)[:, None] ** (6 + 220 * gloss ** 3) * (1.2 + 14 * gloss ** 3); zb[y0:y1, x0:x1][k] = D[k]
    return Image.fromarray((np.clip(img, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8))


def draw(done, out):
    """Waiting, over the bar and shut on it, from nearby; the boom's letters from both sides; folded into the bay."""
    wait, over, shut, up = assembled(5.2, 1., .6), assembled(5.2, 1.), assembled(5.2), assembled(0.); H = np.array([0, GRIP_Y - 5.2, GRIP_Z]); B = np.array([0, 1.2, 2.4])
    views = [(shut, (5.4, -.6, -2.6), (0, .1, 1.6), 62), (wait, H + [1.5, .5, -.5], H + [0, .3, 0], 45), (shut, H + [.95, .2, .25], H + [0, .08, 0], 42), (shut, H + [-.45, .28, .62], H + [0, .14, 0], 42), (shut, B + [2.1, .1, -.6], B, 50), (shut, B + [-2.1, .1, -.6], B, 50), (up, (3.2, 1.1, -1.9), (0, 2.3, 1.4), 62), (shut, (1.2, .4, 1.2), (0, 2.6, 2.4), 60)]
    if out.endswith("q.png"): views = views[1:5]
    with ThreadPoolExecutor() as ex: ims = list(ex.map(lambda v: shot(done, *v), views))
    W = Image.new("RGB", (1800, 640 * ((len(ims) + 1) // 2)))
    for i, im in enumerate(ims): W.paste(im, (900 * (i % 2), 640 * (i // 2)))
    W.save(out)


if __name__ == "__main__":
    # draws what is in src/ now: python tools/arm_preview.py arm.png
    import struct, sys; b = (Path(__file__).resolve().parent.parent / "src" / "arm.bin").read_bytes(); o = 4; done = {}
    for _ in range(struct.unpack_from("<i", b)[0]):
        n = b[o]; name = b[o + 1:o + 1 + n].decode(); o += 1 + n; c = struct.unpack_from("<i", b, o)[0]; o += 4; v = np.frombuffer(b, "<f4", c * 8, o).reshape(c, 8); o += c * 32; index = []
        for _ in range(2): c = struct.unpack_from("<i", b, o)[0]; o += 4; index.append(np.frombuffer(b, "<u2", c, o)); o += c * 2
        done[name] = (v, index)
    texture("base"), texture("normal"), texture("surface"); draw(done, sys.argv[1])
