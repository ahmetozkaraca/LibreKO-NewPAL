"""A cached Godot project that holds the imported kit pieces, for renders and for the client's .import files.

The kits in `Client/assets/original/kits` are mirrored to the same `res://` path inside the project,
together with any `.import` file the client already has (so resource uids stay stable), and Godot imports
them headless. `harvest()` copies the resulting `.import` files back next to the client's kit files.
"""
import shutil
import subprocess
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]
CLIENT_KITS = REPO / "Client" / "assets" / "original" / "kits"
RENDER_PROJECT = HERE / "godot"
PROJECT = Path(tempfile.gettempdir()) / "libreko_kit_render"
KITS_IN_PROJECT = PROJECT / "assets" / "original" / "kits"
PROJECT_FILES = ["render.gd", "pack_dds.gd", "sky.gdshader", "water.gdshader"]
CLIENT_TEXTURE_SETTINGS = "[rendering]\n\ntextures/vram_compression/import_etc2_astc=true\n"


def _same(a, b):
    return b.exists() and a.stat().st_size == b.stat().st_size and a.read_bytes() == b.read_bytes()


def _mirror():
    wanted = set()
    for src in CLIENT_KITS.rglob("*"):
        if not src.is_file():
            continue
        rel = src.relative_to(CLIENT_KITS)
        wanted.add(rel.as_posix())
        dst = KITS_IN_PROJECT / rel
        dst.parent.mkdir(parents=True, exist_ok=True)
        if not _same(src, dst):
            shutil.copyfile(src, dst)
    for dst in list(KITS_IN_PROJECT.rglob("*")):
        if not dst.is_file():
            continue
        rel = dst.relative_to(KITS_IN_PROJECT).as_posix()
        base = rel[:-len(".import")] if rel.endswith(".import") else rel
        if base not in wanted:
            dst.unlink()


def prepare(godot):
    PROJECT.mkdir(parents=True, exist_ok=True)
    config = (RENDER_PROJECT / "project.godot").read_text(encoding="utf-8").replace("[rendering]\n",
                                                                                    CLIENT_TEXTURE_SETTINGS)
    if not (PROJECT / "project.godot").exists() or (PROJECT / "project.godot").read_text(encoding="utf-8") != config:
        (PROJECT / "project.godot").write_text(config, encoding="utf-8", newline="\n")
    for name in PROJECT_FILES:
        src = RENDER_PROJECT / name
        if not _same(src, PROJECT / name):
            shutil.copyfile(src, PROJECT / name)
    _mirror()
    res = subprocess.run([godot, "--headless", "--path", str(PROJECT), "--import"], capture_output=True, text=True)
    errors = [ln for ln in (res.stdout + res.stderr).splitlines() if "ERROR" in ln]
    if errors:
        print("\n".join(errors[:20]))
    return PROJECT


def harvest():
    copied = 0
    for imp in KITS_IN_PROJECT.rglob("*.import"):
        rel = imp.relative_to(KITS_IN_PROJECT)
        target = CLIENT_KITS / rel
        if not (CLIENT_KITS / rel.with_suffix("")).exists():
            continue
        text = imp.read_text(encoding="utf-8")
        if not target.exists() or target.read_text(encoding="utf-8") != text:
            target.write_text(text, encoding="utf-8", newline="\n")
            copied += 1
    return copied
