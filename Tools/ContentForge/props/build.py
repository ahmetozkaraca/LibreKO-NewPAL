"""Build the procedural scenery models into Client/assets/original/objects/.

Run from the repository root: python Tools/ContentForge/props/build.py
"""
import os
import sys
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

from props.glb import write_glb  # noqa: E402
from props.mesh import Mesh  # noqa: E402
from props.models import MODELS  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(REPO, "Client", "assets", "original", "objects")
KEEP_IMPORT = '[remap]\n\nimporter="keep"\n'


def build_model(model):
    m = Mesh(seed=zlib.crc32(model.name.encode()))
    model.fn(m)
    parts = m.arrays(*model.ao)
    prims = []
    for part, (pos, nrm, col) in parts.items():
        mat = {"name": f"{model.name}_{part}", "roughness": 0.92}
        if part == "glow":
            mat["emissive"] = (1.0, 1.0, 1.0)
            mat["roughness"] = 0.5
        prims.append({"positions": pos, "normals": nrm, "colors": col, "material": mat})
    return prims


def main():
    os.makedirs(OUT, exist_ok=True)
    wanted = set()
    for name, model in sorted(MODELS.items()):
        path = os.path.join(OUT, name + ".glb")
        write_glb(path, name, build_model(model))
        with open(path + ".import", "w", newline="\n") as f:
            f.write(KEEP_IMPORT)
        wanted |= {name + ".glb", name + ".glb.import"}
    for f in os.listdir(OUT):
        if f not in wanted:
            os.remove(os.path.join(OUT, f))
    print(f"props: {len(MODELS)} models -> {OUT}")


if __name__ == "__main__":
    main()
