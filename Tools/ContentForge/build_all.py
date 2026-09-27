"""Rebuilds all original content in dependency order: python Tools/ContentForge/build_all.py [--skip-renders]."""

import argparse
import subprocess
import sys
from pathlib import Path

FORGE = Path(__file__).resolve().parent
REPO = FORGE.parents[1]

STEPS = [
    ("props", ["props/build.py"]),
    ("terrain", ["terrain/build.py"]),
    ("terrain3d", ["terrain3d/build.py"]),
    ("servermap", ["servermap/build.py"]),
    ("items and skills", ["data/build.py"]),
    ("npcs", ["data/build_npcs.py"]),
    ("fx", ["fx/build.py"]),
    ("ui", ["ui/build.py"]),
    ("renders", ["renders/render.py"]),
]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--skip-renders", action="store_true", help="skip the Godot renders")
    args = ap.parse_args()
    for name, (script, *extra) in STEPS:
        if name == "renders" and args.skip_renders:
            continue
        print(f"== {name}", flush=True)
        subprocess.run([sys.executable, str(FORGE / script), *extra], cwd=REPO, check=True)


if __name__ == "__main__":
    main()
