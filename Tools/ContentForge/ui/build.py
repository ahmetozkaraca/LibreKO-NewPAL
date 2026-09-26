"""UI art generator. Run from the repo root:

    python Tools/ContentForge/ui/build.py [cursors] [target] [icons] [warps] [minimaps] [backgrounds] [--preview DIR]

Without step names it runs every step. Render steps (warps, minimaps, backgrounds) skip zones whose
terrain folder is missing. `--terrain-root DIR` renders from another terrain root (used for tests).
"""
import argparse
import json
import sys
import zlib
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

REPO = HERE.parents[2]
ORIGINAL = REPO / "Client" / "assets" / "original"
KEEP_IMPORT = '[remap]\n\nimporter="keep"\n'

STEPS = ["cursors", "target", "icons", "warps", "minimaps", "backgrounds"]


def write_keep(path):
    Path(str(path) + ".import").write_text(KEEP_IMPORT, encoding="utf-8", newline="\n")


def save_png(img, path):
    path.parent.mkdir(parents=True, exist_ok=True)
    img.save(path, optimize=True)
    write_keep(path)


def seed_of(name):
    return zlib.crc32(name.encode("utf-8")) & 0xFFFF


def build_icons(preview):
    import items
    from sheets import finish, grid_sheet

    out = ORIGINAL / "icons" / "items"
    out.mkdir(parents=True, exist_ok=True)
    index, families = items.plan(REPO)
    rendered = {}
    for name, spec in sorted(families.items()):
        img = finish(items.render(spec, seed_of(name)))
        save_png(img, out / f"{name}.png")
        rendered[name] = img
    wanted = {f"{n}.png" for n in families}
    for stale in out.glob("*.png"):
        if stale.name not in wanted:
            stale.unlink()
            Path(str(stale) + ".import").unlink(missing_ok=True)
    body = json.dumps(dict(sorted(index.items(), key=lambda kv: int(kv[0]))), indent=0, separators=(",", ":"))
    (out / "index.json").write_text(body + "\n", encoding="utf-8", newline="\n")
    write_keep(out / "index.json")
    print(f"icons: {len(families)} families, {len(index)} catalog items")
    if preview:
        names = sorted(rendered)
        groups = {}
        for n in names:
            groups.setdefault(n.split("_")[0], []).append(n)
        for g, ns in groups.items():
            grid_sheet([rendered[n] for n in ns], preview / f"icons_{g}.png", cols=12, scale=2)
            grid_sheet([rendered[n].resize((32, 32)) for n in ns], preview / f"icons_{g}_32.png", cols=24)


def build_cursors(preview):
    import cursors
    cursors.build(ORIGINAL / "cursors", save_png, preview)


def build_target(preview):
    import target
    target.build(ORIGINAL / "target", save_png, preview)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("steps", nargs="*", metavar="step", help=" ".join(STEPS))
    ap.add_argument("--preview", type=Path)
    ap.add_argument("--terrain-root", type=Path)
    ap.add_argument("--out-root", type=Path)
    args = ap.parse_args()
    unknown = [s for s in args.steps if s not in STEPS]
    if unknown:
        ap.error(f"unknown step(s): {', '.join(unknown)}")
    steps = args.steps or STEPS
    if args.preview:
        args.preview.mkdir(parents=True, exist_ok=True)
    for step in steps:
        if step == "icons":
            build_icons(args.preview)
        elif step == "cursors":
            build_cursors(args.preview)
        elif step == "target":
            build_target(args.preview)
        else:
            import renders
            renders.run(step, REPO, args.terrain_root, args.out_root, save_png, args.preview)


if __name__ == "__main__":
    main()
