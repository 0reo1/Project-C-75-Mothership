"""The pictures of the README, from what the self-test shot: python tools/pictures.py <folder with "takes" and "stills"> [name ...]

Each is a moment of a film (take, picture) or a still (its name), cut out by x, y and width (parts of the whole). Also "loadouts", all the classes on one picture, and
"recovery", that moves. The films are shot at 30 pictures a second ("rate 30" among the parts), those over land and sea at 60. Needs numpy, Pillow and OpenCV."""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import develop  # noqa: E402
from PIL import Image, ImageDraw, ImageFont  # noqa: E402

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "docs", "images")
SIZE = (1920, 1080)
WHOLE = (0, 0, 1)
SIGN_CUT = (0.24, 0.2, 0.62)      # (of the stills "sign_...")
PICTURES = {
    "mothership": (("home_approach", 155), WHOLE),
    "drop": (("launch", 95), WHOLE),
    "launch": (("again", 52), (0.0, 0.02, 0.86)),           # (films for the trailer have 24 pictures a second)
    "approach": (("home_approach", 64), WHOLE),
    "clamp": (("home_clamp", 206), WHOLE),
    "caught": (("home_lift", 16), WHOLE),
    "folding": (("home_lift", 58), WHOLE),
    "all_at_once": ("20b_full_house_front", (0.06, 0.04, 0.9)),
    "laser": (("laser_-75", 30), WHOLE),
    "interceptor": (("interceptor_fires", 9), (0.1, 0.1, 0.84)),
    "ship_killer": (("ship_killer_fires_Corvette1", 28), (0.24, 0.16, 0.66)),
    "ship_run": (("ship_run", 236), WHOLE),
    "ship_hit": (("ship_run", 304), (0.05, 0.02, 0.9)),
    "hive_release": (("hive_release", 106), (0.1, 0.1, 0.76)),
    "wasp": (("wasps_low", 284), (0, 0.06, 0.92)),
    "wasps_hit": (("wasps_hit", 262), (0.06, 0.06, 0.88)),
    "hive_family": ("hive_a", (0.08, 0.07, 0.88)),
    "hive_parade": (("parade_go", 122), WHOLE),
    "enemy_chased": (("strike_one", 112), (0.0, 0.1, 0.9)),
    "enemy_hit": (("strike_one", 164), (0.16, 0.14, 0.77)),
    "pods": ("04_pods", WHOLE),
    "break_away": ("23_pod_breaks_away", (0.2, 0.0, 0.78)),
    "guardian": ("43_guardian_above_4", (0.14, 0.14, 0.8)),
    "escort": ("41_escort_beside_5", (0.08, 0.1, 0.92)),
    "livery": ("22_camouflage_pods", WHOLE),
    # (pairb_, sign_, hive_a and all_1 were taken with a part of the self-test that isn't in this version)
    "drone_livery": ("pairb_1", (0.08, 0.06, 0.88)),
    "drone_livery_grey": ("pairb_0", (0.08, 0.06, 0.88)),
    "drone_livery_white": ("pairb_2", (0.08, 0.06, 0.88)),
    "swarm": ("swarm_letting_go", (0.24, 0.26, 0.6)),
    "strike": ("25_hit_GroundStrike_2", (0.1, 0.05, 0.8)),
    "radar_hunter": ("50_arad_side_1", (0.02, 0.1, 0.84)),
    "scout": ("scout_sends", (0.1, 0.12, 0.78)),
    "computer": ("carrier_of_the_enemy", (0.04, 0.06, 0.9)),
    "formation": ("all_1", WHOLE),
    "nomm": (("home_lift", 40), (0.4, 0.0, 0.5625)),       # a square one, for the mod manager's list
}
FILL = {"scout": 1.8, "radar_hunter": 1.8}      # those in the shadow: so much more light there
# the classes, what they carry, and which of them are new
CLASSES = [("hive", "HIVE", "12 Wasps, small jet drones", True), ("ship_killer", "SHIP KILLER", "4 AGM-59", True), ("interceptor", "INTERCEPTOR", "4 AAM-32", True), ("scout", "SCOUT", "4 Eyeball, 2 IRM-S2", True),
           ("swarm", "SWARM", "12 GS25", True), ("decoy", "DECOY", "radar reflectors, 2 IRM-S2", True), ("guardian", "GUARDIAN", "2 laser turrets, 2 IRM-S2", False), ("radar_hunter", "RADAR HUNTER", "2 ARAD-58, 2 AGM-48", False),
           ("strike", "STRIKE", "2 PAB-250LR, 2 AGM-48", False), ("jammer", "JAMMER", "2 radar jammers, 2 AGM-48", False), ("gunfighter", "GUNFIGHTER", "2 cannon, 2 IRM-S2", False), ("a2a", "A2A", "2 AAM-29, 2 IRM-S2", False),
           ("a2g", "A2G", "6 AGM-48", False)]


def font(size, bold=True):
    f = ImageFont.truetype("bahnschrift.ttf", size)
    try:
        f.set_variation_by_axes([700 if bold else 400, 100])
    except OSError:
        pass
    return f


def loadouts(folder):
    """The Hive large, the other twelve round about it."""
    w, h = 480, 270
    im = Image.new("RGB", (w * 4, h * 4))
    cells = [(2, 0), (3, 0), (2, 1), (3, 1)] + [(x, y) for y in (2, 3) for x in range(4)]
    for k, (key, name, arms, new) in enumerate(CLASSES):
        big = 2 if k == 0 else 1
        x, y = (0, 0) if k == 0 else cells[k - 1]
        left = 0.2 if key == "guardian" else 0.1        # (its turret is further in front)
        p = develop.develop(os.path.join(folder, "stills", f"cine_bay_{key}.exr"), w * big, h * big, cut=(left, 0.0, 0.8)).convert("RGBA")
        d = ImageDraw.Draw(p)
        shade = Image.new("L", (1, h * big), 0)
        for i in range(h * big):
            shade.putpixel((0, i), int(max(0, (i / (h * big) - 0.6) / 0.4) ** 1.2 * 205))
        p.paste((0, 0, 0, 255), (0, 0), shade.resize(p.size))
        f, foot = font(30 if big == 1 else 54), h * big - (36 if big == 1 else 62)
        d.text((14 * big, foot), name, "white", f, anchor="ls")
        d.text((14 * big, h * big - 13 * big), arms, (222, 226, 232), font(19 if big == 1 else 32, False), anchor="ls")
        if new:
            wide = d.textlength(name, f)
            t = font(17 if big == 1 else 28)
            x0, y0 = 14 * big + wide + 12 * big, foot - big
            n = d.textlength("NEW", t)
            d.rounded_rectangle([x0, y0 - 18 * big, x0 + n + 14 * big, y0 + 3 * big], 4 * big, fill=(214, 84, 40, 255))
            d.text((x0 + 7 * big, y0), "NEW", "white", t, anchor="ls")
        im.paste(p.convert("RGB"), (x * w, y * h))
    d = ImageDraw.Draw(im)
    for i in range(1, 4):
        d.line([(i * w, 0 if i > 1 else 2 * h), (i * w, 4 * h)], (10, 12, 16), 3)
        d.line([(0 if i > 1 else 2 * w, i * h), (4 * w, i * h)], (10, 12, 16), 3)
    return im


# in the order they have in src/marks.png, after the nineteen numbers
SIGNS = ["a2a", "a2g", "gunfighter", "strike", "jammer", "guardian", "radar_hunter", "ship_killer", "swarm", "scout", "interceptor", "decoy", "hive"]


def signs(folder):
    """Every class in the light, with its sign on nose and wing, and the sign by itself beside its name. The Hive large, the other twelve round about it."""
    w, h = 480, 270
    marks = Image.open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "marks.png")).convert("L")
    im = Image.new("RGB", (w * 4, h * 4))
    cells = [(2, 0), (3, 0), (2, 1), (3, 1)] + [(x, y) for y in (2, 3) for x in range(4)]
    for k, (key, name, _, _) in enumerate(CLASSES):
        big = 2 if k == 0 else 1
        x, y = (0, 0) if k == 0 else cells[k - 1]
        p = develop.develop(os.path.join(folder, "stills", f"cine_sign_{key}.exr"), w * big, h * big, cut=SIGN_CUT).convert("RGBA")
        shade = Image.new("L", (1, h * big), 0)
        for i in range(h * big):
            shade.putpixel((0, i), int(max(0, (i / (h * big) - 0.62) / 0.38) ** 1.1 * 215))
        p.paste((0, 0, 0, 255), (0, 0), shade.resize(p.size))
        n = 19 + SIGNS.index(key)
        size = 46 * big
        sign = marks.crop((n % 8 * 256, n // 8 * 256, n % 8 * 256 + 256, n // 8 * 256 + 256)).resize((size, size), Image.LANCZOS)
        p.paste((255, 255, 255, 255), (12 * big, h * big - size - 9 * big), sign)
        ImageDraw.Draw(p).text((12 * big + size + 11 * big, h * big - 9 * big - size // 2), name, "white", font(27 if big == 1 else 50), anchor="lm")
        im.paste(p.convert("RGB"), (x * w, y * h))
    d = ImageDraw.Draw(im)
    for i in range(1, 4):
        d.line([(i * w, 0 if i > 1 else 2 * h), (i * w, 4 * h)], (10, 12, 16), 3)
        d.line([(0 if i > 1 else 2 * w, i * h), (4 * w, i * h)], (10, 12, 16), 3)
    return im


def recovery(folder, out, w=960, h=540, rate=30, shot=30):
    """The clamp comes down and closes, the wings fold, and up it goes."""
    from concurrent.futures import ThreadPoolExecutor
    steps = shot // rate

    def small(f):
        a = Image.open(f)
        a.draft("RGB", (w, h))      # (decoded at half or a quarter of its size: quicker)
        return a.convert("RGB").resize((w, h), Image.LANCZOS)

    files = [os.path.join(folder, "takes", "take_home_clamp", f"{i:05d}.jpg") for i in range(165, 240, steps)] + [os.path.join(folder, "takes", "take_home_lift", f"{i:05d}.jpg") for i in range(3, 210, steps)]
    with ThreadPoolExecutor(8) as pool:
        all_ = list(pool.map(small, files))
    all_[0].save(out, save_all=True, append_images=all_[1:], duration=1000 // rate, loop=0, quality=60, method=2)


def main():
    folder, names = sys.argv[1], sys.argv[2:]
    for name, (what, cut) in PICTURES.items():
        if names and name not in names:
            continue
        path = os.path.join(folder, "takes", f"take_{what[0]}", f"{what[1]:05d}.jpg") if isinstance(what, tuple) else os.path.join(folder, "stills", f"cine_{what}.exr")
        develop.develop(path, *((512, 512) if name == "nomm" else SIZE), cut=cut, sharpen=0.3, fill=FILL.get(name, 0.0)).save(os.path.join(OUT, name + ".jpg"), quality=90, optimize=True)
        print(name, os.path.getsize(os.path.join(OUT, name + ".jpg")) // 1024, "KB")
    if not names or "signs" in names:
        signs(folder).save(os.path.join(OUT, "signs.jpg"), quality=90, optimize=True)
    if not names or "loadouts" in names:
        loadouts(folder).save(os.path.join(OUT, "loadouts.jpg"), quality=90, optimize=True)
        print("loadouts", os.path.getsize(os.path.join(OUT, "loadouts.jpg")) // 1024, "KB")
    if not names or "recovery" in names:
        recovery(folder, os.path.join(OUT, "recovery.webp"))
        print("recovery", os.path.getsize(os.path.join(OUT, "recovery.webp")) // 1024, "KB")


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    main()
