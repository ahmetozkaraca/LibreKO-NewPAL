"""Procedural effect meshes in the shape format FxDefinitionParser.ParseShape reads."""

import math


def _round(values):
    return [round(v, 4) for v in values]


def cylinder(segments=32, repeat=2.0, top=1.0, bottom=1.0):
    pos, uv, idx = [], [], []
    for i in range(segments + 1):
        a = 2 * math.pi * i / segments
        c, s = math.cos(a), math.sin(a)
        u = repeat * i / segments
        pos += [bottom * c, 0.0, bottom * s, top * c, 1.0, top * s]
        uv += [u, 1.0, u, 0.0]
    for i in range(segments):
        b = i * 2
        idx += [b, b + 1, b + 2, b + 1, b + 3, b + 2]
    return pos, uv, idx


def dome(rings=12, segments=32, repeat=3.0, full=False):
    pos, uv, idx = [], [], []
    top = math.pi if full else math.pi / 2
    for r in range(rings + 1):
        phi = top * r / rings
        y, rad = math.cos(phi), math.sin(phi)
        for i in range(segments + 1):
            a = 2 * math.pi * i / segments
            pos += [rad * math.cos(a), y, rad * math.sin(a)]
            uv += [repeat * i / segments, r / rings]
    row = segments + 1
    for r in range(rings):
        for i in range(segments):
            a = r * row + i
            b = a + row
            idx += [a, b, a + 1, a + 1, b, b + 1]
    return pos, uv, idx


def streak():
    pos = [
        -0.5, 0.0, -1.0, 0.5, 0.0, -1.0, 0.5, 0.0, 0.0, -0.5, 0.0, 0.0,
        0.0, -0.5, -1.0, 0.0, 0.5, -1.0, 0.0, 0.5, 0.0, 0.0, -0.5, 0.0,
    ]
    uv = [0, 1, 0, 0, 1, 0, 1, 1, 0, 1, 0, 0, 1, 0, 1, 1]
    idx = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7]
    return pos, uv, idx


def shape(geometry, tex, color=(1.0, 1.0, 1.0, 1.0)):
    pos, uv, idx = geometry
    return {
        "base": {"scale": [1.0, 1.0, 1.0], "rot": [0.0, 0.0, 0.0, 1.0]},
        "wholeFrame": 0,
        "parts": [{
            "tex": tex,
            "color": list(color),
            "pos": _round(pos),
            "uv": _round(uv),
            "idx": idx,
        }],
    }


GEOMETRY = {
    "cylinder": lambda: cylinder(),
    "cone": lambda: cylinder(top=1.0, bottom=0.35),
    "dome": lambda: dome(),
    "sphere": lambda: dome(rings=16, full=True),
    "streak": lambda: streak(),
}
