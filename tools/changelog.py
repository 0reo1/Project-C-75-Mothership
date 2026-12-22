"""Keeps CHANGELOG.md true: the releases on GitHub are made from it, and nothing is published without it.

    python tools/changelog.py check [commit]     what a push needs: the version is the same everywhere, and if the mod has
                                                 changed since that commit, the changelog has too
    python tools/changelog.py check v1.2.0       what a release needs: that version's own section, dated, nothing left over
                                                 under "Unreleased"
    python tools/changelog.py notes v1.2.0       the release's text: .github/release-notes.md with that section in it
    python tools/changelog.py release 1.2.0      "Unreleased" becomes that version, with today's date

A push that changes nothing for players says [no changelog] in its commit message.
"""
import datetime, os, re, subprocess, sys

HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPO = "https://github.com/0reo1/Project-C-75-Mothership"
MOD = ("src/", "dist/MercatorStealthPods.dll")
KINDS = ("Added", "Changed", "Fixed", "Removed", "Known issues")


def text(path):
    with open(os.path.join(HERE, path), encoding="utf-8") as f:
        return f.read()


def sections():
    """[(version, date, what is written there)], newest first."""
    body = re.split(r"\n\[Unreleased\]: ", text("CHANGELOG.md"), maxsplit=1)[0]
    parts = re.split(r"^## \[([^\]]+)\](?: - (\S+))?[ \t]*$", body, flags=re.M)
    return [(parts[i], parts[i + 1], parts[i + 2].strip()) for i in range(1, len(parts), 3)]


def git(*what):
    r = subprocess.run(["git", "-C", HERE, *what], capture_output=True, text=True, encoding="utf-8")
    return r.stdout.strip() if r.returncode == 0 else None


def problems(what=None):
    said = sections()
    names = [name for name, _, _ in said]
    version = re.search(r'Version = "([\d.]+)"', text("src/Plugin.cs")).group(1)
    project = re.search(r"<Version>([\d.]+)</Version>", text("MercatorStealthPods.csproj")).group(1)
    if version != project:
        yield f"src/Plugin.cs says {version}, MercatorStealthPods.csproj says {project}"
    if not names or names[0] != "Unreleased":
        yield 'the first section isn\'t "Unreleased"'
    numbers = [tuple(map(int, n.split("."))) for n in names[1:]]
    if numbers != sorted(set(numbers), reverse=True):
        yield f"the versions aren't in order: {', '.join(names[1:])}"
    links = text("CHANGELOG.md")
    for name, date, body in said:
        if f"\n[{name}]: {REPO}" not in links:
            yield f"[{name}] has no link at the end"
        if name != "Unreleased" and not re.fullmatch(r"\d{4}-\d\d-\d\d", date or ""):
            yield f"{name} has no date"
        if name != "Unreleased" and "- " not in body:
            yield f"{name} says nothing"
        for kind in re.findall(r"^### (.+?)[ \t]*$", body, flags=re.M):
            if kind not in KINDS:
                yield f'{name}: "{kind}" isn\'t one of {", ".join(KINDS)}'
    if what and re.fullmatch(r"v[\d.]+", what):
        if what[1:] != version:
            yield f"the release is {what}, the mod is {version}"
        if what[1:] not in names:
            yield f"there is no section for {what[1:]}"
        if names and names[0] == "Unreleased" and said[0][2]:
            yield 'something is still under "Unreleased"'
        elif names[1:2] != [what[1:]]:
            yield f"{what[1:]} isn't the newest"
    elif what and git("cat-file", "-e", what + "^{commit}") is not None:
        changed = (git("diff", "--name-only", what) or "").splitlines() + (git("ls-files", "--others", "--exclude-standard") or "").splitlines()
        mod = [p for p in changed if p.startswith(MOD)]
        if mod and "CHANGELOG.md" not in changed and "[no changelog]" not in (git("log", "--format=%B", f"{what}..HEAD") or ""):
            yield f"the mod has changed ({', '.join(mod[:5])}{' and more' if len(mod) > 5 else ''}), CHANGELOG.md hasn't"


def notes(version):
    body = next((b for n, _, b in sections() if n == version), None)
    if body is None:
        sys.exit(f"CHANGELOG.md has no section for {version}")
    return text(".github/release-notes.md").replace("{changes}", body).replace("{version}", version)


def release(version):
    path = os.path.join(HERE, "CHANGELOG.md")
    said, all_ = sections(), text("CHANGELOG.md")
    if not said[0][2]:
        sys.exit('there is nothing under "Unreleased"')
    if any(n == version for n, _, _ in said):
        sys.exit(f"there is a section for {version} already")
    last = said[1][0]
    all_ = all_.replace("## [Unreleased]\n", f"## [Unreleased]\n\n## [{version}] - {datetime.date.today():%Y-%m-%d}\n", 1)
    all_ = re.sub(r"^\[Unreleased\]: .*$", f"[Unreleased]: {REPO}/compare/v{version}...main\n[{version}]: {REPO}/compare/v{last}...v{version}", all_, flags=re.M)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(all_)


def main():
    do, what = (sys.argv[1:] + ["", ""])[:2]
    if do == "check":
        wrong = list(problems(what))
        for w in wrong:
            print(("::error file=CHANGELOG.md::" if os.environ.get("GITHUB_ACTIONS") else "") + w)
        sys.exit(1 if wrong else print("The changelog is up to date."))
    elif do == "notes":
        sys.stdout.reconfigure(encoding="utf-8", newline="\n")
        print(notes(what.lstrip("v")))
    elif do == "release":
        release(what.lstrip("v"))
    else:
        sys.exit(__doc__)


main()
