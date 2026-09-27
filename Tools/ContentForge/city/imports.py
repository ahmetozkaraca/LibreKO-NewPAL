"""Godot .import files for the kit pieces in Client/assets/original/kits.

  python Tools/ContentForge/city/imports.py [--godot <console exe>]

Imports the kits headless in the cached kit project (`renders/kitproject.py`, same res:// paths as the
client) and copies the .import files back next to the client's files, so the editor does not have to.
Textures are VRAM compressed with mipmaps; normal maps use the normal-map compression.
"""
import argparse
import re
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))

from renders import kitproject  # noqa: E402
from renders.render import GODOT  # noqa: E402

VRAM = "compress/mode=2"
NORMAL = "compress/normal_map=1"
MIPMAPS = "mipmaps/generate=true"


def texture_settings(text, normal):
    text = re.sub(r"compress/mode=\d", VRAM, text)
    text = re.sub(r"mipmaps/generate=\w+", MIPMAPS, text)
    if normal:
        text = re.sub(r"compress/normal_map=\d", NORMAL, text)
    return text


def fix_textures():
    changed = 0
    for imp in kitproject.KITS_IN_PROJECT.rglob("textures/*.import"):
        text = imp.read_text(encoding="utf-8")
        fixed = texture_settings(text, "_Normal" in imp.name)
        if fixed != text:
            imp.write_text(fixed, encoding="utf-8", newline="\n")
            changed += 1
    return changed


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--godot", default=GODOT)
    args = ap.parse_args()
    kitproject.prepare(args.godot)
    if fix_textures():
        kitproject.prepare(args.godot)
    print(f"{kitproject.harvest()} .import files updated")


if __name__ == "__main__":
    main()
