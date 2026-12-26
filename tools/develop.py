"""The darkroom for the self-test's pictures (src/SelfTestFilm.cs): it keeps them as .exr, with linear light and all their shades.

  python tools/develop.py sheet <folder> <out.jpg> [columns] [filter]     all of them on one sheet, with their names, to choose from
  python tools/develop.py print <in.exr> <out.jpg|png> [w h] [x y width]  one of them, cut out (parts of its width and height) and made w x h;
                                                                          a picture out of a film (.jpg) as well

Needs numpy, Pillow and OpenCV."""
import glob
import os
import sys

os.environ["OPENCV_IO_ENABLE_OPENEXR"] = "1"
import cv2  # noqa: E402  (it looks at that when it is loaded)
import numpy as np  # noqa: E402
from PIL import Image, ImageDraw, ImageFont  # noqa: E402


def load(path):
    """Linear light, red green blue."""
    a = cv2.imread(path, cv2.IMREAD_UNCHANGED)
    if a is None:
        raise SystemExit(f"can't read {path}")
    if a.dtype == np.uint8:
        return to_linear(a[..., 2::-1].astype(np.float32) / 255).astype(np.float32)
    return np.nan_to_num(a[..., 2::-1].astype(np.float32), nan=0.0, posinf=1.0, neginf=0.0).clip(0, 1)


def to_srgb(a):
    return np.where(a <= 0.0031308, a * 12.92, 1.055 * np.power(np.maximum(a, 1e-9), 1 / 2.4) - 0.055)


def to_linear(a):
    return np.where(a <= 0.04045, a / 12.92, np.power((a + 0.055) / 1.055, 2.4))


def resize(a, w, h):
    """In linear light, as light adds up."""
    if (a.shape[1], a.shape[0]) == (w, h):
        return a
    return cv2.resize(a, (w, h), interpolation=cv2.INTER_AREA if w < a.shape[1] else cv2.INTER_LANCZOS4).clip(0, 1)


def grade(srgb, contrast=0.10, warmth=0.0, saturation=1.06):
    """A gentle curve, like a print: deeper shadows, softer lights."""
    s = srgb * srgb * (3 - 2 * srgb)
    out = srgb + (s - srgb) * contrast * 2
    grey = (out * np.array([0.2126, 0.7152, 0.0722], np.float32)).sum(-1, keepdims=True)
    out = grey + (out - grey) * saturation
    if warmth:
        out = out * np.array([1 + warmth, 1, 1 - warmth], np.float32)
    return out.clip(0, 1)


def eight_bits(srgb, seed=1):
    """With a little noise, below what can be seen: a clear sky keeps its gradient without steps."""
    r = np.random.default_rng(seed)
    noise = r.random(srgb.shape, np.float32) - r.random(srgb.shape, np.float32)
    return (srgb * 255 + 0.5 + noise * 0.6).clip(0, 255).astype(np.uint8)


def develop(path, w=None, h=None, cut=None, sharpen=0.35, fill=0.0, **how):
    a = load(path)
    if cut:
        x, y, wide = cut
        W, H = a.shape[1], a.shape[0]
        width = int(W * wide)
        height = int(width * (h / w if w else H / W))
        left, top = int(W * x), int(H * y)
        a = a[top:top + height, left:left + width]
    if w:
        a = resize(a, w, h)
    if fill:            # what lies in the shadow gets so much more light, and only that: its signs were hardly to be seen
        shade = cv2.GaussianBlur(a.mean(axis=2), (0, 0), a.shape[1] / 160)
        a = (a * (1 + fill * np.exp(-((shade / 0.09) ** 2)))[..., None]).clip(0, 1).astype(np.float32)
    s = to_srgb(a).astype(np.float32)
    if sharpen:
        soft = cv2.GaussianBlur(s, (0, 0), 0.8)
        s = (s + (s - soft) * sharpen).clip(0, 1)
    return Image.fromarray(eight_bits(grade(s, **how)))


def sheet(folder, out, columns=4, only=""):
    files = sorted(f for f in glob.glob(os.path.join(folder, "*.exr")) if only in f)
    w, h = 640, 360
    rows = (len(files) + columns - 1) // columns
    im = Image.new("RGB", (w * columns, (h + 22) * max(rows, 1)), "black")
    d = ImageDraw.Draw(im)
    font = ImageFont.truetype("arial.ttf", 16)
    for i, f in enumerate(files):
        x, y = i % columns * w, i // columns * (h + 22)
        im.paste(develop(f, w, h, sharpen=0.2), (x, y))
        d.text((x + 6, y + h + 2), os.path.basename(f)[5:-4], "white", font)
    im.save(out, quality=88)
    print(len(files), "pictures")


if __name__ == "__main__":
    if len(sys.argv) > 3 and sys.argv[1] == "sheet":
        sheet(sys.argv[2], sys.argv[3], int(sys.argv[4]) if len(sys.argv) > 4 else 4, sys.argv[5] if len(sys.argv) > 5 else "")
    elif len(sys.argv) > 3 and sys.argv[1] == "print":
        n = sys.argv[4:]
        develop(sys.argv[2], *(map(int, n[:2]) if len(n) > 1 else (None, None)), cut=tuple(map(float, n[2:5])) if len(n) > 4 else None).save(sys.argv[3], quality=92)
    else:
        sys.exit(__doc__)
