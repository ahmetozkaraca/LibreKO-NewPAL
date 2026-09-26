"""Mouse cursors: nation pointers, attack sword, repair hammer. Hotspot is the image top-left pixel."""
import json

from PIL import Image

from paint import Canvas, Part, ellipse_mask, glow, line_mask, poly_mask, rgb, ribbon
from sheets import grid_sheet

S = 256
PX = 32

NATIONS = {
    "ka": dict(metal="#8c8e96", trim="#c0402c", gem="#ff4a2a", glow="#ff6a3a"),
    "el": dict(metal="#e4e8f0", trim="#d8b048", gem="#4aa8ff", glow="#7ac0ff"),
}


def pointer(nation, held):
    n = NATIONS[nation]
    cv = Canvas(S)
    tip = (0.03, 0.03)
    body = [tip, (0.1, 0.8), (0.3, 0.6), (0.52, 0.94), (0.66, 0.86), (0.44, 0.52), (0.74, 0.44)]
    mask = poly_mask(S, body)
    inner = poly_mask(S, [(0.12, 0.14), (0.16, 0.62), (0.3, 0.5), (0.52, 0.42)])
    if held:
        glow(cv, mask, rgb(n["glow"]), 10, 0.9)
    Part(mask, "metal", n["metal"], bevel=18, strength=3.2, outline=12, gloss=40).paint(cv)
    Part(inner, "gem" if held else "metal", n["gem"] if held else n["trim"], bevel=14, strength=3, outline=5).paint(cv)
    cuff = poly_mask(S, [(0.3, 0.6), (0.44, 0.52), (0.5, 0.62), (0.36, 0.7)])
    Part(cuff, "metal", n["trim"], bevel=6, outline=5).paint(cv)
    return cv


def sword():
    cv = Canvas(S)
    blade = poly_mask(S, [(0.03, 0.03), (0.24, 0.1), (0.66, 0.52), (0.52, 0.66), (0.1, 0.24)])
    guard = poly_mask(S, ribbon([(0.46, 0.8), (0.8, 0.46)], [0.05, 0.05]))
    grip = poly_mask(S, ribbon([(0.62, 0.62), (0.86, 0.86)], [0.045, 0.045]))
    pommel = ellipse_mask(S, 0.9, 0.9, 0.07, 0.07)
    glow(cv, blade, rgb("#ff5030"), 8, 0.5)
    Part(blade, "metal", "#e8ecf2", bevel=28, profile="ridge", strength=5, outline=12, gloss=60).paint(cv)
    Part(grip, "matte", "#5a2a1a", bevel=8, outline=10, spec=0.3).paint(cv)
    Part(guard, "metal", "#d8a838", bevel=10, outline=10).paint(cv)
    Part(pommel, "metal", "#d8a838", bevel=10, outline=10).paint(cv)
    return cv


def hammer(struck):
    cv = Canvas(S)
    head = poly_mask(S, [(0.03, 0.2), (0.2, 0.03), (0.5, 0.33), (0.33, 0.5)])
    face = poly_mask(S, [(0.03, 0.2), (0.2, 0.03), (0.24, 0.07), (0.07, 0.24)])
    haft = poly_mask(S, ribbon([(0.36, 0.36), (0.92, 0.92)], [0.05, 0.05]))
    if struck:
        for a0, a1 in (((0.02, 0.36), (0.0, 0.5)), ((0.36, 0.02), (0.5, 0.0)), ((0.12, 0.34), (0.1, 0.46)), ((0.34, 0.12), (0.46, 0.1))):
            spark = line_mask(S, [a0, a1], 0.035)
            glow(cv, spark, rgb("#ffb030"), 6, 1.0)
            cv.add(rgb("#fff0a0"), spark)
    Part(haft, "matte", "#7a4c26", bevel=8, outline=10, spec=0.3).paint(cv)
    Part(head, "metal", "#b8bec8", bevel=22, strength=3, outline=12, gloss=45).paint(cv)
    Part(face, "metal", "#ffd060" if struck else "#e8ecf2", bevel=6, outline=0).paint(cv)
    return cv


def render(cv):
    return cv.image().resize((PX, PX), Image.LANCZOS)


def build(out, save_png, preview):
    out.mkdir(parents=True, exist_ok=True)
    made = {
        "ka_idle": pointer("ka", False), "ka_held": pointer("ka", True),
        "el_idle": pointer("el", False), "el_held": pointer("el", True),
        "attack": sword(), "repair": hammer(False), "repair_alt": hammer(True),
    }
    imgs = []
    meta = {"hotspot": [0, 0], "size": [PX, PX], "cursors": {}}
    for name, cv in made.items():
        img = render(cv)
        save_png(img, out / f"{name}.png")
        imgs.append(img)
        meta["cursors"][name] = f"{name}.png"
    (out / "cursors.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"cursors: {len(made)}")
    if preview:
        bgs = []
        for img in imgs:
            for bg in ((40, 70, 40, 255), (200, 190, 170, 255)):
                b = Image.new("RGBA", (PX, PX), bg)
                b.alpha_composite(img)
                bgs.append(b)
        grid_sheet(bgs, preview / "cursors.png", cols=14, scale=4)
