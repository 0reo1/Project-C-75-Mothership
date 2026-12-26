"""Cuts the self-test's takes (src/SelfTestScenes.cs) together, on the beat: python tools/film.py <cut.json> <out.mp4> [--draft] [--sound] [--no-music] [--part 12:20]

The cut (tools/trailer.json): "bpm", and "pieces", one after the other, each so many "beats" long:
  take, from     which take, and from which second of it
  speed          how fast (1: as it was filmed; or [[second, speed], ...], in between it changes gently)
  y, x, zoom     the part of the picture that is shown: -1 its upper end (left end), 1 its lower one; how much nearer ([1, 1.06]: slowly nearer)
  look           this piece by itself: {"light": stops, "warm": .., "contrast": .., "colour": ..}
  punch, flash   the cut hits: so much nearer for a moment; so bright for a moment
  in, out        out of the dark, into it (seconds)
  feed           as a small camera sends it: coarse, bent, with noise, and with nothing any more at the end; with the target marked, and how far it is (track.txt of the take)
  gain, mark, lead, tail   its own sound: louder or quieter (dB); what of the arm's noises lies on which ("last caught"); earlier or later than the picture (s)
  sound          another take's, or none (false)
  bangs          whatever bursts in the picture (marks.txt of the take) is heard, with the game's own explosions ("clip NAME", src/SelfTestFilm.cs): louder or quieter (dB)
A piece without a take is dark. "texts": {"beat", "beats", "kind": title | name | end | pin | card, "title", "text", "x", "y"}. "effects": {"beat", "kind": hit | sub | whoosh | rise | click | static | gone, or "clip": one of the game's sounds, "from", "pitch",
"gain", "length"}. "music": {"take", "from", "beat", "gain", "way": [[beat, dB], ...]}.
--draft: small and quick; --sound: only the sound anew; --part: only those beats. Needs numpy, Pillow and OpenCV; and ffmpeg, if there is one (FFMPEG, or in the path), else what Windows has for it."""
import concurrent.futures as pool
import glob
import json
import math
import os
import shutil
import subprocess
import sys
import wave

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
FFMPEG = os.environ.get("FFMPEG") or shutil.which("ffmpeg")
HZ = 48000


def ease(t):
    t = min(max(t, 0.0), 1.0)
    return t * t * (3 - 2 * t)


def swift(t):
    """Quickly there, gently at rest."""
    return 1 - (1 - min(max(t, 0.0), 1.0)) ** 3


# ---------- the takes ----------

class Take:
    kept = {}

    def __new__(cls, folder, name):
        key = (folder, name)
        if key not in cls.kept:
            cls.kept[key] = super().__new__(cls)
        return cls.kept[key]

    def __init__(self, folder, name):
        if hasattr(self, "files"):
            return
        self.dir = os.path.join(folder, "take_" + name)
        self.files = sorted(glob.glob(os.path.join(self.dir, "*.jpg")))
        if not self.files:
            raise SystemExit(f"no take {name} in {folder}")

        def lines(what):
            p = os.path.join(self.dir, what)
            return open(p, encoding="utf-8").read().splitlines() if os.path.exists(p) else []
        self.rate = int((lines("rate.txt") or ["60"])[0])
        self.track = [None if t == "-" else [float(v) for v in t.split()] for t in lines("track.txt")]
        self.length = len(self.files) / self.rate

    def picture(self, t0, t1):
        """What the shutter sees between those two moments."""
        a, b = t0 * self.rate, t1 * self.rate
        n = len(self.files)
        if b - a < 1.05:
            return cv2.imread(self.files[min(max(int(round(a)), 0), n - 1)])
        total, much = None, 0.0
        for i in range(int(a), int(math.ceil(b))):
            w = min(b, i + 1) - max(a, i)
            if w <= 0.02:
                continue
            p = cv2.imread(self.files[min(max(i, 0), n - 1)]).astype(np.float32)
            total = p * w if total is None else total + p * w
            much += w
        return (total / much + 0.5).astype(np.uint8)


# ---------- the look ----------

def grain(h, w, size, seed=7):
    """One large piece of grain; each picture gets another place of it."""
    r = np.random.default_rng(seed)
    a = r.standard_normal((int(h / size) + 64, int(w / size) + 64, 3)).astype(np.float32)
    a = a * 0.45 + a.mean(2, keepdims=True) * 0.95      # mostly of light, a little of colour
    a = cv2.GaussianBlur(a, (0, 0), 0.62)
    a = cv2.resize(a, None, fx=size, fy=size, interpolation=cv2.INTER_CUBIC)
    return a / a.std()


class Look:
    """From what the game draws to something like film: light added where it is brightest, a soft shoulder, natural colours, grain."""

    def __init__(self, given, w, h):
        self.w, self.h = w, h
        g = dict(light=0.0, warm=0.0, contrast=0.16, colour=0.94, halo=0.10, dark=0.10, grain=0.017, black=0.010)
        g.update(given or {})
        self.g = g
        x = np.arange(256, dtype=np.float32) / 255
        self.linear = np.where(x <= 0.04045, x / 12.92, ((x + 0.055) / 1.055) ** 2.4).astype(np.float32)
        self.noise = grain(h + 512, w + 512, max(1.0, h / 1000)) * min(1.0, 0.45 + h / 1800)
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        r = ((xx / w - 0.5) ** 2 + ((yy / h - 0.5) * 0.72) ** 2) * 4
        self.edge = (1 - g["dark"] * np.clip(r, 0, 1.4) ** 1.5)[..., None].astype(np.float32)
        self.curves = {}

    def curve(self, contrast):
        """Linear light (up to 4 times white) to what is shown; in steps fine enough not to be seen."""
        if contrast not in self.curves:
            x = np.linspace(0, 1, 8192, dtype=np.float64) ** 2 * 4      # (closer together in the dark)
            y = np.where(x < 0.62, x, 0.62 + 0.38 * (1 - np.exp(-(x - 0.62) / 0.38 * 0.93)))      # the shoulder
            y = np.where(y <= 0.0031308, y * 12.92, 1.055 * np.maximum(y, 1e-9) ** (1 / 2.4) - 0.055)
            y = y + (y * y * (3 - 2 * y) - y) * contrast
            b = self.g["black"]
            self.curves[contrast] = (b + (1 - b) * np.clip(y, 0, 1)).astype(np.float32)
        return self.curves[contrast]

    def __call__(self, a, own, i, over=None):
        g = {**self.g, **(own or {})}
        x = cv2.LUT(a, self.linear) if False else np.take(self.linear, a)
        warm, light = g["warm"], 2.0 ** g["light"]
        x *= np.array([1 - warm, 1.0, 1 + warm], np.float32) * light * self.edge
        # what is very bright glows a little, reddish, as on film
        small = cv2.resize(x, (self.w // 4, self.h // 4), interpolation=cv2.INTER_AREA)
        bright = np.maximum(small - 0.72, 0)
        near = cv2.GaussianBlur(bright, (0, 0), self.h / 400)
        far = cv2.GaussianBlur(cv2.resize(bright, None, fx=0.25, fy=0.25, interpolation=cv2.INTER_AREA), (0, 0), self.h / 420)
        glow = near * np.array([0.25, 0.42, 1.0], np.float32) + cv2.resize(far, (near.shape[1], near.shape[0])) * np.array([0.7, 0.75, 1.0], np.float32) * 0.8
        x += cv2.resize(glow, (self.w, self.h), interpolation=cv2.INTER_LINEAR) * g["halo"]
        table = self.curve(round(g["contrast"], 3))
        x = np.take(table, (np.sqrt(np.clip(x * 0.25, 0, 1)) * 8191).astype(np.uint16))
        grey = cv2.transform(x, np.array([[0.0722, 0.7152, 0.2126]], np.float32))[..., None]
        x = grey + (x - grey) * g["colour"]
        if over is not None:
            x = over(x)
            grey = np.clip(grey, 0, 1)
        r = np.random.default_rng(1000 + i)
        dy, dx = int(r.integers(0, 500)), int(r.integers(0, 500))
        x += self.noise[dy:dy + self.h, dx:dx + self.w] * (g["grain"] * (0.35 + 2.6 * grey * (1 - grey)))
        return (np.clip(x, 0, 1) * 255 + 0.5).astype(np.uint8)


def crop(a, w, h, y=0.0, zoom=1.0, dx=0.0, dy=0.0, x=0.0):
    """The part of it that is shown; dx, dy: moved by so much of the picture. Also: where a place of the whole is in it."""
    sh, sw = a.shape[:2]
    cw = sw / zoom
    ch = cw * h / w
    x0 = (sw - cw) * (x + 1) / 2 + dx * sw
    y0 = (sh - ch) * (y + 1) / 2 + dy * sh
    x0, y0 = min(max(x0, 0), sw - cw), min(max(y0, 0), sh - ch)
    if abs(cw - w) < 0.01 and abs(x0 - round(x0)) < 0.01:
        y0 = round(y0)
        out = a[int(y0):int(y0) + h, int(round(x0)):int(round(x0)) + w]
    else:
        m = np.array([[cw / w, 0, x0 + cw / w / 2 - 0.5], [0, ch / h, y0 + ch / h / 2 - 0.5]], np.float32)
        out = cv2.warpAffine(a, m, (w, h), flags=(cv2.INTER_CUBIC if cw <= w * 1.2 else cv2.INTER_AREA) | cv2.WARP_INVERSE_MAP, borderMode=cv2.BORDER_REPLICATE)
    return out, lambda px, py: ((px * sw - x0) * w / cw, ((1 - py) * sh - y0) * h / ch)


# ---------- as a small camera sends it ----------

class Feed:
    def __init__(self, w, h):
        self.w, self.h = w, h
        self.sw, self.sh = 1280, int(1280 * h / w)
        yy, xx = np.mgrid[0:self.sh, 0:self.sw].astype(np.float32)
        u, v = (xx / self.sw - 0.5) * 2, (yy / self.sh - 0.5) * 2 * h / w
        r = u * u + v * v
        k = (1 + 0.10 * r) / (1 + 0.10 * (1 + (h / w) ** 2))
        self.mx, self.my = (u * k / 2 + 0.5) * self.sw, (v * k * w / h / 2 + 0.5) * self.sh
        self.dark = (1 - 0.42 * np.clip(r / 1.17, 0, 1) ** 1.6)[..., None].astype(np.float32)
        self.font = ImageFont.truetype("consola.ttf", 26)

    def __call__(self, a, t, left, at, far, name, i):
        """left: so many seconds until nothing comes any more; at: where the target is in the picture; far: how far away (m)."""
        r = np.random.default_rng(77 + i)
        if left <= 0:
            n = r.integers(0, 255, (self.sh // 2, self.sw // 2, 1)).astype(np.float32) * (0.75 if left > -0.13 else 0.0)
            return cv2.resize(np.repeat(n, 3, 2).astype(np.uint8), (self.w, self.h), interpolation=cv2.INTER_NEAREST)
        s = cv2.resize(a, (self.sw, self.sh), interpolation=cv2.INTER_AREA)
        s = cv2.remap(s, self.mx, self.my, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        over = Image.new("L", (self.sw, self.sh), 0)
        d = ImageDraw.Draw(over)
        cx, cy = self.sw / 2, self.sh / 2
        for x0, x1 in ((cx - 46, cx - 14), (cx + 14, cx + 46)):
            d.line([(x0, cy), (x1, cy)], 210, 2)
        d.line([(cx, cy + 14), (cx, cy + 34)], 210, 2)
        for sx in (-1, 1):
            for sy in (-1, 1):
                x, y = cx + sx * (cx - 54), cy + sy * (cy - 40)
                d.line([(x, y), (x - sx * 34, y)], 170, 2)
                d.line([(x, y), (x, y - sy * 34)], 170, 2)
        d.text((74, 56), name, 225, self.font)
        d.text((self.sw - 74, 56), f"{max(far, 0):05.0f} m", 225, self.font, anchor="ra")
        if at is not None:
            x, y = at[0] * self.sw / self.w, at[1] * self.sh / self.h
            e = min(max(22000 / max(far, 60), 15), 120)
            if -50 < x < self.sw + 50 and -50 < y < self.sh + 50 and far > 25:
                for sx in (-1, 1):
                    for sy in (-1, 1):
                        d.line([(x + sx * e, y + sy * e * 0.72), (x + sx * e * 0.55, y + sy * e * 0.72)], 255, 2)
                        d.line([(x + sx * e, y + sy * e * 0.72), (x + sx * e, y + sy * e * 0.32)], 255, 2)
        o = np.asarray(over, np.float32)[..., None] / 255
        x = s.astype(np.float32) * self.dark
        grey = x.mean(2, keepdims=True)
        x = grey + (x - grey) * 0.62
        x = x * 1.10 - 6
        x = x * (1 - o * 0.9) + np.array([225, 250, 235], np.float32) * o * 0.9
        x += r.standard_normal((self.sh, self.sw, 1)).astype(np.float32) * 9 + cv2.resize(r.standard_normal((self.sh // 6, self.sw // 6, 3)).astype(np.float32), (self.sw, self.sh)) * 6
        x[::3] *= 0.93
        # the nearer it is to the ground, the worse it gets
        bad = np.clip(1 - left / 0.9, 0, 1) ** 1.5
        for _ in range(int(r.poisson(0.25 + 9 * bad))):
            y0, hh = int(r.integers(0, self.sh - 4)), int(r.integers(2, 10 + int(46 * bad)))
            x[y0:y0 + hh] = np.roll(x[y0:y0 + hh], int(r.normal(0, 14 + 90 * bad)), 1)
            if r.random() < 0.35 + 0.4 * bad:
                x[y0:y0 + hh // 2 + 1] += r.standard_normal((min(hh // 2 + 1, self.sh - y0), self.sw, 1)) * 70
        return cv2.resize(np.clip(x, 0, 255).astype(np.uint8), (self.w, self.h), interpolation=cv2.INTER_LINEAR)


# ---------- what is written ----------

def font(size, bold=False, wide=100):
    f = ImageFont.truetype("bahnschrift.ttf", max(int(round(size)), 6))
    try:
        f.set_variation_by_axes([bold if isinstance(bold, int) and not isinstance(bold, bool) else 700 if bold else 350, wide])
    except OSError:
        pass
    return f


def letters(draw, x, y, text, f, fill, space, middle=False):
    """Letters a little apart, as on a title. Returns how wide it is."""
    width = sum(draw.textlength(c, f) + space for c in text) - space
    if middle:
        x -= width / 2
    for c in text:
        draw.text((x, y), c, fill, f, anchor="ls")
        x += draw.textlength(c, f) + space
    return width


class Text:
    """Comes and goes by itself; seconds since its first beat, seconds until its last."""
    AMBER = (1.0, 0.62, 0.22)

    def __init__(self, given, w, h):
        self.g, self.w, self.h, self.u = given, w, h, h / 1600
        self.kind = given.get("kind", "name")

    def layer(self, draw_it, soft=None):
        """Only the part of it that is needed: (where, how much of it, its shade)."""
        im = Image.new("L", (self.w, self.h), 0)
        draw_it(ImageDraw.Draw(im))
        box = im.getbbox()
        if box is None:
            return None
        p = int(60 * self.u)
        box = (max(box[0] - p, 0), max(box[1] - p, 0), min(box[2] + p, self.w), min(box[3] + p, self.h))
        im = im.crop(box)
        a = np.asarray(im, np.float32) / 255
        shade = cv2.GaussianBlur(a, (0, 0), (soft or 14) * self.u)
        return (slice(box[1], box[3]), slice(box[0], box[2])), a[..., None], np.clip(shade * 1.5, 0, 1)[..., None]

    @staticmethod
    def put(x, layer, much, colour=(1.0, 1.0, 1.0), shade=0.5):
        if layer is None or much <= 0:
            return x
        where, a, s = layer
        part = x[where]
        part = part * (1 - s * shade * much)
        x[where] = part * (1 - a * much) + np.array(colour[::-1], np.float32) * a * much
        return x

    def __call__(self, x, t, left, pin=None):
        u, w, h, g = self.u, self.w, self.h, self.g
        away = ease(left / 0.22)
        if self.kind == "card":
            # a few words, in the middle, wide apart, that come and go quietly
            size, k = g.get("size", 92) * u, min(t / max(t + left, 0.1), 1.0)
            much = ease(t / g.get("in", 0.35)) * ease(left / g.get("out", 0.3))
            space = (g.get("space", 20) + 7 * k) * u
            rows = g["title"].split("\n")
            y = h * g.get("y", 0.5) + (0.35 - 0.6 * (len(rows) - 1)) * size
            f = font(size, g.get("bold", 500))
            for i, row in enumerate(rows):
                x = self.put(x, self.layer(lambda d: letters(d, w / 2, y + 1.55 * size * i, row, f, 255, space, True), 22), much, shade=g.get("shade", 0.35))
            return x
        if self.kind in ("title", "end"):
            y = h * g.get("y", 0.5)
            size, k = g.get("size", 178) * u, swift(t / 1.6)
            space = (18 + 16 * (0.55 * k + 0.45 * min(t / 4, 1))) * u
            much = ease((t - 0.02) / 0.28) * away
            big = font(size, True)
            x = self.put(x, self.layer(lambda d: letters(d, w / 2, y, g["title"], big, 255, space, True), 26), much, shade=0.42)
            line = swift((t - 0.12) / 0.7)
            if g.get("text"):
                rows = g["text"].split("\n")
                x = self.put(x, self.layer(lambda d: d.rectangle([w / 2 - 250 * u * line, y + 47 * u, w / 2 + 250 * u * line, y + 51 * u], 255)), much, self.AMBER, 0.2)
                for i, row in enumerate(rows):
                    more = g.get("small", 1.0)                  # (larger lines below the title, for phones)
                    f = font((66 if i == 0 else 52) * u * more, 500 if i == 0 else 380 if more == 1 else 440)
                    x = self.put(x, self.layer(lambda d: letters(d, w / 2, y + (142 + 84 * i) * u * more, row, f, 255, (12 if i == 0 else 5) * u, True)), ease((t - 0.25 - 0.12 * i) / 0.35) * away, shade=0.45)
            return x
        if self.kind == "pin" and pin is None:
            return x
        x0, y0 = (g.get("x", 0.055) * w, g.get("y", 0.80) * h) if self.kind != "pin" else (pin[0] + 60 * u, pin[1] - 60 * u)
        line, up, below = swift(t / 0.22), swift((t - 0.06) / 0.34), swift((t - 0.17) / 0.36)
        f, small = font(98 * u, True), font(56 * u, 430)
        slide = (1 - up) * 60 * u

        def bar(d):
            top, low = y0 - 78 * u, y0 + (90 if g.get("text") else 10) * u
            mid = (top + low) / 2
            d.rectangle([x0, mid - (mid - top) * line, x0 + 9 * u, mid + (low - mid) * line], 255)
        x = self.put(x, self.layer(bar), away, self.AMBER, 0.35)
        x = self.put(x, self.layer(lambda d: letters(d, x0 + 42 * u - slide, y0, g["title"], f, 255, 8 * u)), up * away, shade=0.6)
        if g.get("text"):
            x = self.put(x, self.layer(lambda d: letters(d, x0 + 43 * u - (1 - below) * 44 * u, y0 + 80 * u, g["text"], small, 255, 2 * u)), below * away, shade=0.6)
        return x


# ---------- the sound ----------

def hear(path):
    """Left and right, 48000 a second."""
    with wave.open(path, "rb") as f:
        channels, rate = f.getnchannels(), f.getframerate()
        a = np.frombuffer(f.readframes(f.getnframes()), "<i2").reshape(-1, channels).astype(np.float32) / 32768
    if channels == 1:
        a = np.repeat(a, 2, 1)
    elif channels > 2:
        a = np.stack([a[:, 0] + 0.6 * a[:, 2::2].sum(1), a[:, 1] + 0.6 * a[:, 3::2].sum(1)], 1)
    if rate != HZ:
        x = np.arange(int(len(a) * HZ / rate)) * rate / HZ
        a = np.stack([np.interp(x, np.arange(len(a)), a[:, c]) for c in (0, 1)], 1)
    return a.astype(np.float32)


def passed(a, low=None, high=None, steep=2):
    """Only what is between those two (Hz)."""
    n = 1 << int(math.ceil(math.log2(len(a) + 2048)))
    f = np.fft.rfftfreq(n, 1 / HZ)
    way = np.ones_like(f)
    if low:
        way *= 1 / np.sqrt(1 + (low / np.maximum(f, 0.1)) ** (2 * steep))
    if high:
        way *= 1 / np.sqrt(1 + (f / high) ** (2 * steep))
    b = np.fft.irfft(np.fft.rfft(a, n, 0) * (way[:, None] if a.ndim > 1 else way), n, 0)
    return b[:len(a)].astype(np.float32)


def hall(a, long=1.4, much=0.35, high=3500, seed=3):
    r = np.random.default_rng(seed)
    n = int(long * 2.2 * HZ)
    t = np.arange(n) / HZ
    room = passed(r.standard_normal((n, 2)).astype(np.float32) * np.exp(-t / long * 3.2)[:, None], 90, high)
    room /= np.sqrt((room ** 2).sum(0))
    size = 1 << int(math.ceil(math.log2(len(a) + n)))
    wet = np.fft.irfft(np.fft.rfft(a, size, 0) * np.fft.rfft(room, size, 0), size, 0)[:len(a) + n]
    out = np.zeros((len(a) + n, 2), np.float32)
    out[:len(a)] += a
    return (out + wet.astype(np.float32) * much)


def moving(length, tone, level, wide=0.55, seed=1):
    """Noise whose colour moves: tone (Hz) and level at each moment, given as functions of 0..1."""
    r = np.random.default_rng(seed)
    n, step, size = int(length * HZ), 512, 2048
    a = r.standard_normal((n + 2 * size, 2)).astype(np.float32)
    f = np.maximum(np.fft.rfftfreq(size, 1 / HZ), 1)
    window = np.hanning(size).astype(np.float32)[:, None]
    out = np.zeros_like(a)
    for s in range(0, n + size, step):
        k = min(s / n, 1)
        shape = np.exp(-0.5 * ((np.log2(f) - np.log2(tone(k))) / wide) ** 2) * level(k)
        out[s:s + size] += np.fft.irfft(np.fft.rfft(a[s:s + size] * window, axis=0) * shape[:, None], size, axis=0) * window
    out = out[size // 2:size // 2 + n]
    return out / (np.abs(out).max() + 1e-9)


def made(kind, length=None):
    """Noises of the film itself. The first number of what is returned: at which moment of it the cut is."""
    def t(s):
        return np.arange(int(s * HZ), dtype=np.float32) / HZ

    def deep(s, f0, f1, fall):
        x = t(s)
        f = f1 + (f0 - f1) * np.exp(-x / 0.09)
        a = np.sin(2 * np.pi * np.cumsum(f) / HZ) * np.exp(-x / fall)
        return np.tanh(1.6 * a)
    if kind == "sub":
        a = deep(length or 2.2, 92, 34, 0.62)
        return 0.0, np.stack([a, a], 1)
    if kind == "hit":
        s = length or 2.4
        x = t(s)
        r = np.random.default_rng(5)
        body = passed(r.standard_normal((len(x), 2)).astype(np.float32) * np.exp(-x / 0.13)[:, None], 60, 900) * 5
        snap = passed(r.standard_normal((len(x), 2)).astype(np.float32) * np.exp(-x / 0.018)[:, None], 1200, 9000) * 0.9
        a = deep(s, 110, 38, 0.5)[:, None] * 0.95 + np.tanh(body) * 0.55 + snap * 0.5
        return 0.0, hall(a * 0.8, 1.7, 0.5, 2600)
    if kind == "whoosh":
        s = length or 0.75
        return s * 0.62, moving(s, lambda k: 260 * 2 ** (3.4 * math.sin(math.pi * min(k / 1.24, 1)) ** 2), lambda k: math.sin(math.pi * min(k / 1.24, 1)) ** 2.4 if k < 0.62 else math.exp(-(k - 0.62) * 9), seed=9)
    if kind == "rise":
        s = length or 4.0
        a = moving(s, lambda k: 180 * 2 ** (4.6 * k ** 1.4), lambda k: k ** 2.6, 0.5, 21)
        x = t(s)[:len(a)]
        f = 55 * 2 ** (1.2 * (x / s) ** 2)
        tone = np.sin(2 * np.pi * np.cumsum(f) / HZ) * (x / s) ** 2.2
        return s, a * 0.75 + (tone * 0.5)[:, None]
    if kind == "click":
        x = t(0.06)
        a = np.sin(2 * np.pi * 2300 * x) * np.exp(-x / 0.006) + np.sin(2 * np.pi * 950 * x) * np.exp(-x / 0.010) * 0.6
        return 0.0, np.stack([a, a], 1)
    if kind in ("static", "gone"):
        s = length or 0.4
        r = np.random.default_rng(31)
        a = passed(r.standard_normal((int(s * HZ), 2)).astype(np.float32), 700, 8500)
        a[:, 1] = a[:, 0] * 0.8 + a[:, 1] * 0.2
        gate = np.repeat((r.random(int(s * 120) + 1) < 0.8).astype(np.float32), HZ // 120)[:len(a)]
        return (0.0 if kind == "static" else s), a / 4 * gate[:, None]
    raise SystemExit("no such noise: " + kind)


class Bangs:
    """The game's explosions, near and far away."""
    NEAR = ("Explosion_fireball_large1", "Explosion_fireball_large2", "explosion_large", "AmmoBunkerExplosion1")
    MID = ("Explosion_fireball_med1", "Explosion_fireball_med2", "Explosion_fireball_med3", "explosion_med1", "groundburst_small1")
    FAR = ("AmmoBunkerExplosion2", "AmmoBunkerExplosion3", "Explosion_fireball_med1", "Explosion_fireball_med3")

    def __init__(self, folder):
        self.folder, self.kept, self.r = folder, {}, np.random.default_rng(11)

    def clip(self, name, pitch=1.0):
        if name not in self.kept:
            p = os.path.join(self.folder, "take_clip_" + name.replace(" ", "_"), "sound.wav")
            if not os.path.exists(p):
                raise SystemExit("no clip " + name)
            a = hear(p)
            loud = np.abs(a).max(1)
            first = int(np.argmax(loud > 0.02 * loud.max()))        # (it begins at once)
            self.kept[name] = a[max(first - 48, 0):] / (loud.max() or 1)
        a = self.kept[name]
        if abs(pitch - 1) > 0.004:
            x = np.arange(int(len(a) / pitch)) * pitch
            a = np.stack([np.interp(x, np.arange(len(a)), a[:, c]) for c in (0, 1)], 1).astype(np.float32)
        return a

    def __call__(self, far, kilos):
        """That much explosive so far away (m): what is heard of it."""
        kinds = self.NEAR if far < 140 else self.MID if far < 900 else self.FAR
        kinds = [k for k in kinds if os.path.isdir(os.path.join(self.folder, "take_clip_" + k))]
        a = self.clip(kinds[int(self.r.integers(len(kinds)))], float(self.r.uniform(0.86, 1.1)))
        loud = (max(kilos, 0.5) / 8) ** 0.22 * (160 / max(far, 60)) ** 0.62
        if far > 120:
            a = passed(a, None, 9000 * (120 / far) ** 0.75 + 350, 1)
        side = float(self.r.uniform(-0.25, 0.25))
        return a * np.array([1 - side, 1 + side], np.float32) * min(loud, 1.6)


def loudness(a):
    """As broadcasters measure it (LUFS)."""
    n = 1 << int(math.ceil(math.log2(len(a))))
    z = np.exp(-2j * np.pi * np.fft.rfftfreq(n, 1))

    def way(b, c):
        return (b[0] + b[1] * z + b[2] * z * z) / (1 + c[0] * z + c[1] * z * z)
    k = way((1.53512485958697, -2.69169618940638, 1.19839281085285), (-1.69065929318241, 0.73248077421585)) * way((1.0, -2.0, 1.0), (-1.99004745483398, 0.99007225036621))
    p = (np.fft.irfft(np.fft.rfft(a, n, 0) * k[:, None], n, 0)[:len(a)] ** 2).sum(1)
    c = np.concatenate([[0], np.cumsum(p)])
    size, step = int(0.4 * HZ), int(0.1 * HZ)
    m = np.array([(c[s + size] - c[s]) / size for s in range(0, len(a) - size, step)]) + 1e-12
    loud = -0.691 + 10 * np.log10(m)
    m = m[loud > -70]
    loud = loud[loud > -70]
    if not len(m):
        return -99.0
    gate = -0.691 + 10 * math.log10(m.mean()) - 10
    return -0.691 + 10 * math.log10(m[loud > gate].mean())


def limited(a, most=0.89):
    """Nothing above that; what would be is made quieter in time, gently."""
    peak = np.abs(a).max(1)[:, None].astype(np.float32)
    peak = cv2.dilate(peak, np.ones((int(0.006 * HZ) | 1, 1), np.uint8))
    much = np.minimum(1, most / np.maximum(peak, 1e-6))
    much = cv2.erode(much, np.ones((int(0.030 * HZ) | 1, 1), np.uint8))
    much = cv2.GaussianBlur(much, (1, int(0.024 * HZ) | 1), 0, borderType=cv2.BORDER_REPLICATE)
    return np.clip(a * much.reshape(-1, 1), -most, most)


# ---------- the cut ----------

class Piece:
    def __init__(self, given, folder, sounds, first, count, rate):
        self.g, self.first, self.count, self.rate = given, first, count, rate
        self.take = Take(folder, given["take"]) if given.get("take") else None
        # which moment of the take each picture shows
        way = given.get("speed", 1.0)
        way = [[0, way]] if not isinstance(way, list) else way
        x, v = [p[0] for p in way], [p[1] for p in way]
        t, at = given.get("from", 0.0), []
        for i in range(count + 1):
            at.append(t)
            for s in range(4):
                t += float(np.interp((i + s / 4) / rate, x, v)) / rate / 4
        self.at = at
        if self.take and at[count - 1] > self.take.length + 0.01:
            print(f"  ({given['take']} is {at[count - 1] - self.take.length:.2f} s too short)")
        self.sound = os.path.join(sounds, "take_" + (given.get("sound") or given["take"]), "sound.wav") if given.get("sound", True) and (given.get("take") or given.get("sound")) else None
        self.late = 0.0                                     # how much later something is heard than it is seen

        def marks(where):
            p = os.path.join(where, "marks.txt")
            return [line.split(" ", 1) for line in open(p, encoding="utf-8").read().splitlines()] if os.path.exists(p) else []
        # what bursts in it: when (seconds from its beginning), how far away, how much
        self.bangs = []
        if self.take and "bangs" in given:
            for t, what in marks(self.take.dir):
                w = what.split()
                if w[0] == "bang" and self.at[0] - 2.5 < float(t) < self.at[count - 1] + 0.1:
                    i = float(np.interp(float(t), self.at, np.arange(count + 1))) if float(t) >= self.at[0] else (float(t) - self.at[0]) * rate
                    self.bangs.append((i / rate, float(w[1]), float(w[3])))
        if self.sound and self.take:
            seen, heard = marks(self.take.dir), marks(os.path.dirname(self.sound))
            want = given.get("mark")
            if isinstance(want, (int, float)):
                self.late = float(want)
            elif want:                                      # several arms may be at it: the last one is the one in the picture
                what, last = (want[5:], -1) if want.startswith("last ") else (want, 0)
                a, b = ([float(t) for t, n in m if n.startswith(what)] for m in (seen, heard))
                if a and b:
                    self.late = b[last] - a[last]

    def picture(self, i, look, feed, w, h, over):
        g = self.g
        if not self.take:
            return look(np.zeros((h, w, 3), np.uint8), g.get("look"), self.first + i, over)
        t = self.at[i]
        a = self.take.picture(t, t + max(self.at[i + 1] - t, 0) * 0.5)
        s, k = i / self.rate, i / max(self.count - 1, 1)
        z = g.get("zoom", 1.0)
        z = z if not isinstance(z, list) else z[0] + (z[1] - z[0]) * k
        dx = dy = 0.0
        if g.get("punch"):
            z += g["punch"] * math.exp(-s / 0.10)
            dx, dy = (g["punch"] * 0.30 * math.exp(-s / 0.13) * math.sin(s * f + p) for f, p in ((61, 0.4), (73, 1.9)))
        y = g.get("y", 0.0)
        y = y if not isinstance(y, list) else y[0] + (y[1] - y[0]) * ease(k)
        a, to = crop(a, w, h, y, max(z, 1.0), dx, dy, g.get("x", 0.0))
        pin = None
        if self.take.track:
            p = self.take.track[min(int(round(t * self.take.rate)), len(self.take.track) - 1)]
            if p and p[2] > 0:
                pin = (*to(p[0], p[1]), p[3])
        if g.get("feed"):
            left = g.get("gone", self.take.length - 0.42) - t
            a = feed(a, t, left, pin[:2] if pin else None, pin[2] if pin else 0, g["feed"] if isinstance(g["feed"], str) else "", self.first + i)
        a = look(a, {**({"halo": 0.04, "grain": 0.008} if g.get("feed") else {}), **(g.get("look") or {})}, self.first + i, (lambda x: over(x, pin)) if over else None)
        light = min(ease(s / g["in"]) if g.get("in") else 1, ease((self.count - 1 - i) / self.rate / g["out"]) if g.get("out") else 1)
        if g.get("flash"):
            f = g["flash"] * math.exp(-s / 0.07)
            if f > 0.01:
                a = cv2.addWeighted(a, 1.0, np.full_like(a, 255), min(f, 1), 0)
        return a if light >= 1 else cv2.convertScaleAbs(a, alpha=light)


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    part = next((sys.argv[i + 1] for i, a in enumerate(sys.argv) if a == "--part"), None)
    if part in args:
        args.remove(part)
    cut, out = json.load(open(args[0], encoding="utf-8")), args[1]
    draft, base = "--draft" in sys.argv, os.path.dirname(os.path.abspath(args[0]))
    folder, sounds = os.path.join(base, cut["folder"]), os.path.join(base, cut.get("sounds", cut["folder"]))
    w, h = (960, 400) if draft else (cut.get("width", 3840), cut.get("height", 1600))
    rate, beat = cut.get("rate", 24), 60 / cut["bpm"]

    def frame(b):
        return int(round(b * beat * rate))
    pieces, b = [], 0.0
    for p in cut["pieces"]:
        pieces.append(Piece(p, folder, sounds, frame(b), frame(b + p["beats"]) - frame(b), rate))
        p["beat"] = b
        b += p["beats"]
    count, seconds = frame(b), b * beat
    first, last = (frame(float(part.split(":")[0])), min(frame(float(part.split(":")[1])), count)) if part else (0, count)
    texts = [(Text(t, w, h), frame(t["beat"]), frame(t["beat"] + t["beats"])) for t in cut.get("texts", [])]
    print(f"{b:.0f} beats, {seconds:.1f} s, {len(pieces)} pieces, {w} x {h}, {rate} a second")

    # ---- the sound
    total = np.zeros((int(seconds * HZ) + HZ, 2), np.float32)

    def lay(a, at, gain, onto=total):
        s = int(round(at * HZ))
        a = a[max(0, -s):]
        s = max(s, 0)
        a = a[:max(len(onto) - s, 0)]
        onto[s:s + len(a)] += a * 10 ** (gain / 20)
    for p in pieces:
        if not p.sound or not os.path.exists(p.sound) or p.g.get("quiet"):
            continue
        lead, tail, long = p.g.get("lead", 0.0), p.g.get("tail", 0.06), p.count / rate
        a = hear(p.sound)
        s = int(round((p.at[0] + p.late - lead) * HZ))
        a = np.concatenate([np.zeros((max(0, -s), 2), np.float32), a[max(0, s):]])[:int((lead + long + tail) * HZ)]
        rms = float(np.sqrt((a ** 2).mean())) if len(a) else 0
        if rms > 1e-5:
            a = a * min(12.0, 0.11 / rms) ** 0.7
        up, down = int(max(lead, 0.015) * HZ), int(max(tail, 0.03) * HZ)
        if len(a) > up + down:
            a[:up] *= np.linspace(0, 1, up, dtype=np.float32)[:, None] ** 1.5
            a[-down:] *= np.linspace(1, 0, down, dtype=np.float32)[:, None] ** 1.5
        lay(np.tanh(a * 1.2), p.first / rate - lead, p.g.get("gain", 0) + cut.get("scene", 0))
    bangs = Bangs(sounds)
    for p in pieces:
        if not p.bangs:
            continue
        own = np.zeros_like(total)
        for at, far, kilos in p.bangs:
            lay(bangs(far, kilos), p.first / rate + at + min(far / 343, 3.0) * p.g.get("distance", 0.12), 0, own)
        # it is over when the picture is, but for its echo
        a, z = int(p.first / rate * HZ), int((p.first + p.count) / rate * HZ)
        own[:a] = 0
        long = int(p.g.get("echo", 0.5) * HZ)
        own[z:z + long] *= np.linspace(1, 0, long, dtype=np.float32)[:len(own[z:z + long]), None] ** 2
        own[z + long:] = 0
        total += np.tanh(own * 1.1) * 10 ** ((p.g["bangs"] + cut.get("scene", 0)) / 20)
    for e in cut.get("effects", []):
        if e.get("clip"):
            a = bangs.clip(e["clip"], e.get("pitch", 1.0))[int(e.get("from", 0) * HZ):]
            if e.get("length"):
                a = a[:int(e["length"] * HZ)].copy()
                down = min(int(0.25 * HZ), len(a) // 2)
                a[-down:] *= np.linspace(1, 0, down, dtype=np.float32)[:, None]
            at = e.get("before", 0.0)
        else:
            at, a = made(e["kind"], e.get("length"))
        lay(a.astype(np.float32), e["beat"] * beat - at, e.get("gain", -6))
    m = cut.get("music")
    if m and "--no-music" not in sys.argv:
        song = np.zeros_like(total)
        a = hear(os.path.join(sounds, "take_" + m["take"], "sound.wav"))
        a = a[int(m.get("from", 0) * HZ):]
        lay(a / (np.abs(a).max() or 1), m.get("beat", 0) * beat, m.get("gain", -7), song)
        way = m.get("way", [[0, 0]])
        t = np.arange(len(song), dtype=np.float32) / HZ / beat
        song *= (10 ** (np.interp(t, [x[0] for x in way], [x[1] for x in way]) / 20))[:, None].astype(np.float32)
        # it makes room for what is loud
        level = np.sqrt(cv2.GaussianBlur(cv2.resize((total ** 2).mean(1)[:, None], (1, len(total) // 480), interpolation=cv2.INTER_AREA), (1, 25), 0))[:, 0]
        song *= np.interp(np.arange(len(song)) / 480, np.arange(len(level)), 1 / (1 + cut.get("room", 0.8) * level))[:, None].astype(np.float32)

        def level(a, p):
            part = a[int(p.first / rate * HZ):int((p.first + p.count) / rate * HZ)]
            return 20 * math.log10(float(np.sqrt((part ** 2).mean())) + 1e-5)
        for p in pieces:
            print(f"{p.first / rate:5.1f} s {p.count / rate:4.1f}  {p.g.get('take', '(dark)'):14} what is there {level(total, p):4.0f} dB, music {level(song, p):4.0f} dB")
        total += song
    total = total[:int(seconds * HZ)]
    if part:
        total = total[int(first / rate * HZ):int(last / rate * HZ)]
    fade = int(0.02 * HZ)
    total[-fade:] *= np.linspace(1, 0, fade, dtype=np.float32)[:, None]
    for _ in range(3):                                      # as loud as others are on YouTube
        total = limited(total * 10 ** ((cut.get("loudness", -14.0) - loudness(total)) / 20))
    print(f"loudness {loudness(total):.1f} LUFS, highest {np.abs(total).max():.2f}")
    sound = out[:-4] + ".wav"
    with wave.open(sound, "wb") as f:
        f.setnchannels(2)
        f.setsampwidth(2)
        f.setframerate(HZ)
        f.writeframes((total * 32767).astype("<i2").tobytes())

    # ---- the pictures
    look, feed = Look(cut.get("look"), w, h), Feed(w, h)
    order = [(p, i) for p in pieces for i in range(p.count)][first:last]

    def make(x):
        p, i = x
        n = p.first + i
        now = [(t, (n - a) / rate, (z - 1 - n) / rate) for t, a, z in texts if a <= n < z]

        def over(a, pin=None):
            for t, since, left in now:
                a = t(a, since, left, pin)
            return a
        return p.picture(i, look, feed, w, h, over if now else None)
    silent = out[:-4] + "_silent.mp4"
    if "--sound" not in sys.argv:
        if FFMPEG:
            good = ["-c:v", "libx264", "-preset", "veryfast", "-crf", "20"] if draft else ["-c:v", "hevc_nvenc", "-preset", "p7", "-tune", "hq", "-rc", "vbr", "-cq", str(cut.get("quality", 17)), "-b:v", "0",
                                                                                          "-maxrate", "240M", "-bufsize", "480M", "-spatial-aq", "1", "-temporal-aq", "1", "-tag:v", "hvc1"]
            film = subprocess.Popen([FFMPEG, "-hide_banner", "-loglevel", "error", "-y", "-f", "rawvideo", "-pix_fmt", "bgr24", "-s", f"{w}x{h}", "-r", str(rate), "-i", "-",
                                     "-vf", "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p", *good, "-color_primaries", "bt709", "-color_trc", "bt709", "-colorspace", "bt709", silent], stdin=subprocess.PIPE)
            write, close = (lambda a: film.stdin.write(a.tobytes())), (lambda: (film.stdin.close(), film.wait()))
        else:
            film = cv2.VideoWriter(silent, cv2.CAP_MSMF, cv2.VideoWriter_fourcc(*("HEVC" if w > 2560 else "H264")), rate, (w, h))
            if not film.isOpened():
                raise SystemExit("Windows won't encode that")
            write, close = film.write, film.release
        cv2.setNumThreads(2)
        with pool.ThreadPoolExecutor(12 if draft else 9) as work:
            for k in range(0, len(order), 24):
                for a in work.map(make, order[k:k + 24]):
                    write(a)
        close()
    if FFMPEG:
        subprocess.run([FFMPEG, "-hide_banner", "-loglevel", "error", "-y", "-i", silent, "-i", sound, "-map", "0:v", "-map", "1:a", "-c:v", "copy", "-c:a", "aac", "-b:a", "320k", "-movflags", "+faststart", out], check=True)
    else:
        subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", os.path.join(HERE, "film_sound.ps1"), os.path.abspath(silent), os.path.abspath(sound), os.path.abspath(out),
                        str(w), str(h), str(cut.get("bits", 90_000_000) if not draft else 8_000_000), str(rate)], check=True)
    print(f"{out}: {os.path.getsize(out) / 1e6:.1f} MB")


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    main()
