"""Packs the download for players: the mod, with the mod loader it needs (BepInEx, as its authors publish it).

    python tools/pack.py [folder]        writes C-75-Mothership.zip into the folder (default: pack)

The release workflow runs this too, so what is tested here is what players get. The version comes from src/Plugin.cs.
"""
import hashlib, io, os, re, sys, urllib.request, zipfile

BEPINEX = "5.4.23.6"
URL = f"https://github.com/BepInEx/BepInEx/releases/download/v{BEPINEX}/BepInEx_win_x64_{BEPINEX}.zip"
SHA256 = "6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755"
MOD = "BepInEx/plugins/MercatorStealthPods/"

here = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def text(path):
    with open(os.path.join(here, path), encoding="utf-8") as f:
        return f.read()


def loader(keep):
    """BepInEx's own zip, downloaded once; anything but the expected file is refused."""
    path = os.path.join(keep, os.path.basename(URL))
    if os.path.exists(path):
        with open(path, "rb") as f:
            data = f.read()
    else:
        with urllib.request.urlopen(URL, timeout=60) as r:
            data = r.read()
    if hashlib.sha256(data).hexdigest() != SHA256:
        sys.exit(f"{URL} isn't the file it should be")
    with open(path, "wb") as f:
        f.write(data)
    return zipfile.ZipFile(io.BytesIO(data))


def main():
    to = sys.argv[1] if len(sys.argv) > 1 else "pack"
    os.makedirs(to, exist_ok=True)
    version = re.search(r'Version = "([\d.]+)"', text("src/Plugin.cs")).group(1)
    notice = [line[2:] for line in text("README.md").split("## Notice", 1)[1].split("\n## ", 1)[0].splitlines() if line.startswith("> ")]
    assert notice, "the README has no notice"
    windows = lambda s: s.replace("\r\n", "\n").replace("\n", "\r\n")
    out = os.path.join(to, "C-75-Mothership.zip")
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        z.writestr("HOW TO INSTALL.txt", windows(text("tools/how_to_install.txt").replace("{version}", version)))
        bepinex = loader(to)
        for item in bepinex.infolist():
            if item.filename != "changelog.txt" and not item.is_dir():      # BepInEx's own news: of no use in the game's folder
                z.writestr(item.filename, bepinex.read(item))
        z.writestr("BepInEx/LICENSES.txt", windows(text("tools/bepinex_licences.txt")))
        z.write(os.path.join(here, "dist", "MercatorStealthPods.dll"), MOD + "MercatorStealthPods.dll")
        z.writestr(MOD + "CHANGELOG.txt", windows(text("CHANGELOG.md")))
        z.writestr(MOD + "LICENSE.txt", windows(text("LICENSE")))
        z.writestr(MOD + "NOTICE.txt", windows("\n".join(notice) + "\n"))
    print(f"{out}: version {version}, {os.path.getsize(out) / 1e6:.1f} MB")
    for item in zipfile.ZipFile(out).infolist():
        print(f"{item.file_size:>10}  {item.filename}")


main()
