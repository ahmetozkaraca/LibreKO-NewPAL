"""Weapon icons: one design per weapon type, detail and material grow with the tier."""
import numpy as np

from paint import Part, curve, ellipse_mask, glow, line_mask, poly_mask, ribbon, rgb, transform, value_noise
from style import R, RUNE, background, halo, shadow, sparkles, tier

DIAG = 45.0


def _place(pts, scale=1.2, angle=DIAG, offset=(0.0, 0.0)):
    return transform(pts, angle, scale, offset=offset)


def _pm(pts, **kw):
    return poly_mask(R, _place(pts, **kw))


def _leather(seed, t):
    n = value_noise(R, 10, seed, 3)
    return 0.8 + 0.4 * n


def _grip_wrap(y0, y1, x, w, t, seed, kw):
    p = tier(t)
    grip = _pm([(x - w, y0), (x + w, y0), (x + w, y1), (x - w, y1)], **kw)
    stripes = np.zeros_like(grip)
    steps = 6
    for i in range(steps):
        a = y0 + (y1 - y0) * (i + 0.15) / steps
        b = a + (y1 - y0) * 0.35 / steps
        stripes += _pm([(x - w, a), (x + w, a + 0.012), (x + w, b + 0.012), (x - w, b)], **kw)
    tex = 0.75 + 0.35 * np.clip(stripes, 0, 1) * _leather(seed, t)
    return Part(grip, "matte", p["grip"], bevel=6, tex=tex, spec=0.25, gloss=14)


def _runes(y0, y1, x, t, kw, count=5, size=0.012):
    m = np.zeros((R, R), np.float32)
    for i in range(count):
        cy = y0 + (y1 - y0) * (i + 0.5) / count
        s = size
        shape = i % 3
        if shape == 0:
            pts = [(x - s, cy - s * 1.6), (x + s, cy), (x - s, cy + s * 1.6)]
            m = np.maximum(m, line_mask(R, _place(pts, **kw), 0.009))
        elif shape == 1:
            pts = [(x, cy - s * 1.7), (x, cy + s * 1.7)]
            m = np.maximum(m, line_mask(R, _place(pts, **kw), 0.009))
            m = np.maximum(m, line_mask(R, _place([(x - s, cy - s), (x + s, cy + s * 0.2)], **kw), 0.008))
        else:
            pts = [(x - s, cy + s * 1.5), (x, cy - s * 1.5), (x + s, cy + s * 1.5)]
            m = np.maximum(m, line_mask(R, _place(pts, **kw), 0.009))
    return m


def _finish(cv, t, seed):
    sparkles(cv, t, seed)
    return cv


def _metal_tint(t, dark=False):
    p = tier(t)
    return rgb(p["metal"]) * (0.55 if dark else 1.0)


def sword(t, seed, two_handed=False):
    p = tier(t)
    kw = dict(scale=1.36 if two_handed else 1.28)
    cx = 0.5
    tip, guard_y, grip_end = (0.02, 0.66, 0.9) if two_handed else (0.06, 0.64, 0.84)
    w = (0.064 if two_handed else 0.054) + 0.003 * t
    if t >= 3:
        prof = [(tip, 0.0), (tip + 0.07, w * 0.95), (tip + 0.2, w * 1.08), (guard_y - 0.12, w * 0.92), (guard_y, w * 1.0)]
    else:
        prof = [(tip, 0.0), (tip + 0.08, w), (guard_y, w)]
    left = [(cx - hw, y) for y, hw in prof]
    right = [(cx + hw, y) for y, hw in reversed(prof)]
    blade_pts = left + right
    blade = _pm(blade_pts, **kw)
    metal = _metal_tint(t, dark=(t == 5))
    cv = background(t)
    halo(cv, t)
    shadow(cv, blade)
    if t == 6:
        glow(cv, blade, rgb(p["glow"]), 7, 0.8)
    elif t == 5:
        glow(cv, blade, rgb(RUNE[5]), 6, 0.35)
    Part(blade, "metal", metal, bevel=w * R * 0.9, profile="ridge", strength=5.0, gloss=60).paint(cv)
    fuller = _pm([(cx - w * 0.18, tip + 0.13), (cx + w * 0.18, tip + 0.13), (cx + w * 0.22, guard_y - 0.02),
                  (cx - w * 0.22, guard_y - 0.02)], **kw)
    if t >= 2:
        cv.over(metal * 0.45, fuller * 0.55)
    if t >= 5:
        core = _pm([(cx - w * 0.16, tip + 0.1), (cx + w * 0.16, tip + 0.1), (cx + w * 0.2, guard_y - 0.03),
                    (cx - w * 0.2, guard_y - 0.03)], **kw)
        glow(cv, core, rgb(RUNE[t]), 5, 1.3)
        cv.over(rgb(RUNE[t]) * 1.1, core)
        cv.add(rgb("#ffffff"), core * 0.35)
    if t >= 4:
        edge = np.clip(blade - _pm([(x * 0.86 + cx * 0.14, y + 0.012) for x, y in blade_pts], **kw), 0, 1)
        cv.add(rgb(p["trim"]) * 0.5, edge * 0.8)
    gw = (0.13 if two_handed else 0.105) + 0.01 * min(t, 4)
    gh = 0.028 + 0.002 * t
    if t >= 4:
        guard_pts = [(cx - gw, guard_y - gh * 1.9), (cx - gw * 0.6, guard_y - gh * 0.2), (cx, guard_y - gh * 0.6),
                     (cx + gw * 0.6, guard_y - gh * 0.2), (cx + gw, guard_y - gh * 1.9), (cx + gw * 0.9, guard_y + gh),
                     (cx, guard_y + gh * 1.3), (cx - gw * 0.9, guard_y + gh)]
    elif t == 3:
        guard_pts = [(cx - gw, guard_y - gh * 0.9), (cx + gw, guard_y - gh * 0.9), (cx + gw * 0.92, guard_y + gh),
                     (cx - gw * 0.92, guard_y + gh)]
        guard_pts = [guard_pts[0], (cx, guard_y - gh * 1.4), guard_pts[1], guard_pts[2], (cx, guard_y + gh * 1.6), guard_pts[3]]
    else:
        guard_pts = [(cx - gw, guard_y - gh), (cx + gw, guard_y - gh), (cx + gw, guard_y + gh), (cx - gw, guard_y + gh)]
    guard = _pm(guard_pts, **kw)
    trim = rgb(p["trim"])
    _grip_wrap(guard_y + gh, grip_end, cx, 0.022 if not two_handed else 0.026, t, seed, kw).paint(cv)
    Part(guard, "metal", trim, bevel=7, strength=3.5, gloss=30).paint(cv)
    if t >= 3:
        gm = ellipse_mask(R, *_place([(cx, guard_y)], **kw)[0], 0.022, 0.022)
        Part(gm, "gem", p["gem"], bevel=6, outline=2.5).paint(cv)
    pr = 0.034 + 0.003 * t
    pc = _place([(cx, grip_end + pr * 0.7)], **kw)[0]
    pommel = ellipse_mask(R, pc[0], pc[1], pr, pr)
    Part(pommel, "metal", trim, bevel=8, strength=3.0).paint(cv)
    if t >= 4:
        pg = ellipse_mask(R, pc[0], pc[1], pr * 0.5, pr * 0.5)
        Part(pg, "gem", p["gem"], bevel=5, outline=2).paint(cv)
    return _finish(cv, t, seed)


def greataxe(t, seed, spear=False):
    p = tier(t)
    kw = dict(scale=1.26 if spear else 1.2)
    cx = 0.5
    dy = 0.12 if spear else 0.0
    haft = _pm([(cx - 0.024, 0.08), (cx + 0.024, 0.08), (cx + 0.024, 0.94), (cx - 0.024, 0.94)], **kw)
    reach = 0.26 if spear else 0.34
    head_pts = list(curve((cx + 0.02, 0.1 + dy), (cx + reach, 0.12 + dy), (cx + reach - 0.04, 0.36 + dy), 16)) + \
        list(curve((cx + reach - 0.04, 0.36 + dy), (cx + 0.16, 0.3 + dy), (cx + 0.02, 0.32 + dy), 10))
    if spear:
        back_pts = [(cx - 0.02, 0.14 + dy), (cx - 0.16, 0.2 + dy), (cx - 0.02, 0.26 + dy)]
    else:
        back_pts = list(curve((cx - 0.02, 0.14), (cx - 0.24, 0.1), (cx - 0.22, 0.34), 12)) + \
            list(curve((cx - 0.22, 0.34), (cx - 0.14, 0.26), (cx - 0.02, 0.28), 8))
    head = np.maximum(_pm(head_pts, **kw), _pm(back_pts, **kw))
    cv = background(t)
    halo(cv, t)
    shadow(cv, np.maximum(haft, head))
    wood = value_noise(R, 6, seed + 3, 2)
    Part(haft, "matte", "#5a3a22" if t < 5 else p["grip"], bevel=6, tex=0.75 + 0.4 * wood, spec=0.2).paint(cv)
    if t >= 5:
        glow(cv, head, rgb(RUNE[t]), 8, 0.5)
    Part(head, "metal", _metal_tint(t, dark=(t == 5)), bevel=16, profile="ridge", strength=4.0, gloss=50).paint(cv)
    if spear:
        tip = _pm([(cx - 0.035, 0.14), (cx - 0.045, 0.06), (cx, -0.04), (cx + 0.045, 0.06), (cx + 0.035, 0.14)], **kw)
        Part(tip, "metal", _metal_tint(t, dark=(t == 5)), bevel=10, profile="ridge", strength=5, gloss=60).paint(cv)
    socket = _pm([(cx - 0.04, 0.12 + dy), (cx + 0.04, 0.12 + dy), (cx + 0.04, 0.34 + dy), (cx - 0.04, 0.34 + dy)], **kw)
    Part(socket, "metal", p["trim"], bevel=6).paint(cv)
    if not spear:
        spike = _pm([(cx - 0.02, 0.1), (cx, 0.0), (cx + 0.02, 0.1)], **kw)
        Part(spike, "metal", p["trim"], bevel=5).paint(cv)
    runes = _runes(0.16 + dy, 0.3 + dy, cx + 0.16, t, kw, count=3, size=0.014)
    if t >= 5:
        glow(cv, runes, rgb(RUNE[t]), 4, 1.2)
        cv.over(rgb(RUNE[t]), runes)
    cap = ellipse_mask(R, *_place([(cx, 0.95)], **kw)[0], 0.035, 0.035)
    Part(cap, "metal", p["trim"], bevel=6).paint(cv)
    return _finish(cv, t, seed)


def dagger(t, seed):
    p = tier(t)
    kw = dict(scale=1.18, offset=(0.0, 0.0))
    cx = 0.5
    w = 0.05 + 0.003 * t
    tip, guard_y, grip_end = 0.1, 0.58, 0.83
    spine = [(cx + 0.03 * np.sin(s * 1.4), tip + (guard_y - tip) * s) for s in np.linspace(0, 1, 14)]
    widths = [(w * min(1, s * 4) * (1 - 0.15 * s), w * min(1, s * 3.2)) for s in np.linspace(0, 1, 14)]
    blade_pts = ribbon(spine, widths)
    blade = _pm(blade_pts, **kw)
    cv = background(t)
    halo(cv, t)
    shadow(cv, blade)
    if t >= 5:
        glow(cv, blade, rgb(RUNE[t] if t == 5 else p["glow"]), 6, 0.5)
    Part(blade, "metal", _metal_tint(t, dark=(t == 5)), bevel=w * R * 0.8, profile="ridge", strength=5, gloss=60).paint(cv)
    if t >= 5:
        core = _pm(ribbon(spine[3:-1], [w * 0.16] * len(spine[3:-1])), **kw)
        glow(cv, core, rgb(RUNE[t]), 4, 1.2)
        cv.over(rgb(RUNE[t]), core)
        cv.add(rgb("#ffffff"), core * 0.3)
    gw = 0.075 + 0.008 * min(t, 4)
    if t >= 3:
        guard_pts = [(cx - gw, guard_y - 0.05), (cx - gw * 0.4, guard_y - 0.005), (cx + gw * 0.4, guard_y - 0.005),
                     (cx + gw, guard_y - 0.05), (cx + gw * 0.8, guard_y + 0.03), (cx - gw * 0.8, guard_y + 0.03)]
    else:
        guard_pts = [(cx - gw, guard_y - 0.012), (cx + gw, guard_y - 0.012), (cx + gw, guard_y + 0.025), (cx - gw, guard_y + 0.025)]
    _grip_wrap(guard_y + 0.02, grip_end, cx, 0.024, t, seed, kw).paint(cv)
    Part(_pm(guard_pts, **kw), "metal", p["trim"], bevel=6).paint(cv)
    pc = _place([(cx, grip_end + 0.025)], **kw)[0]
    Part(ellipse_mask(R, pc[0], pc[1], 0.035, 0.035), "metal", p["trim"], bevel=6).paint(cv)
    if t >= 4:
        Part(ellipse_mask(R, pc[0], pc[1], 0.018, 0.018), "gem", p["gem"], bevel=4, outline=2).paint(cv)
    return _finish(cv, t, seed)


def bow(t, seed):
    p = tier(t)
    kw = dict(scale=0.9, angle=45.0)
    cx = 0.43
    sx = cx - 0.12
    bulge = 0.2 + 0.01 * t
    if t >= 3:
        upper = list(curve((sx - 0.04, 0.06), (sx + 0.02, 0.12), (sx + 0.06, 0.16), 6)) +             list(curve((sx + 0.06, 0.16), (cx + bulge, 0.27), (cx + 0.12, 0.5), 14))[1:]
    else:
        upper = list(curve((sx, 0.07), (cx + bulge, 0.2), (cx + 0.12, 0.5), 18))
    lower = [(x, 1.0 - y) for x, y in reversed(upper)]
    limb = upper + lower[1:]
    n = len(limb)
    widths = [0.014 + 0.022 * (1 - abs(i / (n - 1) - 0.5) * 2) ** 0.8 for i in range(n)]
    bow_mask = _pm(ribbon(limb, widths), **kw)
    string = line_mask(R, _place([limb[0], (sx - 0.02, 0.5), limb[-1]], **kw), 0.008)
    arrow = line_mask(R, _place([(sx - 0.02, 0.5), (cx + 0.24, 0.5)], **kw), 0.013)
    head = _pm([(cx + 0.22, 0.462), (cx + 0.33, 0.5), (cx + 0.22, 0.538)], **kw)
    fletch = _pm([(sx - 0.04, 0.5), (sx + 0.0, 0.455), (sx + 0.08, 0.455), (sx + 0.05, 0.5), (sx + 0.08, 0.545),
                  (sx + 0.0, 0.545)], **kw)
    cv = background(t)
    halo(cv, t)
    shadow(cv, bow_mask)
    cv.over(rgb("#e8e2d0") * (1.0 if t < 6 else 1.2), string * 0.95)
    wood = "#7a4c28" if t <= 2 else ("#3c2a3e" if t == 5 else ("#f1ead8" if t == 6 else "#5b3320"))
    if t >= 5:
        glow(cv, bow_mask, rgb(RUNE[t]), 6, 0.45)
    Part(arrow, "matte", "#9a7a50", bevel=3, outline=3).paint(cv)
    Part(fletch, "matte", "#c83c30" if t < 4 else p["gem"], bevel=3, outline=3).paint(cv)
    Part(head, "metal", p["metal"], bevel=5, outline=3).paint(cv)
    Part(bow_mask, "matte" if t < 6 else "metal", wood if t < 6 else p["metal"], bevel=7, strength=4,
         tex=0.8 + 0.35 * value_noise(R, 8, seed, 2), spec=0.35, gloss=20).paint(cv)
    gx = cx + 0.12
    grip = _pm([(gx - 0.035, 0.43), (gx + 0.035, 0.43), (gx + 0.035, 0.57), (gx - 0.035, 0.57)], **kw)
    Part(grip, "matte", p["grip"], bevel=4, spec=0.3).paint(cv)
    if t >= 2:
        for y in (0.3, 0.7):
            cap = _pm([(0, y - 0.018), (1, y - 0.018), (1, y + 0.018), (0, y + 0.018)], **kw) * bow_mask
            Part(cap, "metal", p["trim"], bevel=3, outline=1.5).paint(cv)
    if t >= 4:
        gm = ellipse_mask(R, *_place([(gx, 0.5)], **kw)[0], 0.022, 0.022)
        Part(gm, "gem", p["gem"], bevel=4, outline=2).paint(cv)
    return _finish(cv, t, seed)


def staff(t, seed, element):
    p = tier(t)
    kw = dict(scale=1.26)
    cx = 0.5
    orb_col = {"fire": ["#ff9a3c", "#ff6a1a", "#ffb640", "#ffd05a", "#ff5a1e", "#fff0a0"],
               "ice": ["#9fd8ff", "#6fc3ff", "#8aa8ff", "#b58cff", "#6ae8ff", "#e8fbff"]}[element][t - 1]
    glow_col = "#ff7a1e" if element == "fire" else "#6fbfff"
    shaft = _pm(ribbon([(cx + 0.004 * np.sin(s * 7), 0.2 + 0.76 * s) for s in np.linspace(0, 1, 16)],
                       [0.027 - 0.006 * s for s in np.linspace(0, 1, 16)]), **kw)
    cv = background(t)
    halo(cv, t, color=glow_col, scale=1.0)
    shadow(cv, shaft)
    wood = value_noise(R, 7, seed, 2)
    shaft_col = {1: "#6a4527", 2: "#5e3a22", 3: "#2f3448", 4: "#4a2436", 5: "#2a1c20", 6: "#ece4d0"}[t]
    Part(shaft, "matte" if t < 6 else "metal", shaft_col, bevel=5, tex=0.75 + 0.45 * wood, spec=0.25).paint(cv)
    for yy in (0.52, 0.8) if t >= 2 else (0.8,):
        band = _pm([(cx - 0.028, yy), (cx + 0.028, yy), (cx + 0.028, yy + 0.03), (cx - 0.028, yy + 0.03)], **kw)
        Part(band, "metal", p["trim"], bevel=4, outline=2.5).paint(cv)
    oc = _place([(cx, 0.15)], **kw)[0]
    r = 0.075 + 0.007 * t
    orb = ellipse_mask(R, oc[0], oc[1], r, r)
    if element == "fire":
        claws = [_pm([(cx + s * 0.02, 0.24), (cx + s * (0.1 + 0.01 * t), 0.14), (cx + s * 0.05, 0.05 - 0.005 * t),
                      (cx + s * 0.075, 0.15), (cx + s * 0.03, 0.2)], **kw) for s in (-1, 1)]
    else:
        claws = [_pm([(cx + s * 0.018, 0.25), (cx + s * 0.085, 0.2), (cx + s * (0.09 + 0.008 * t), 0.06 - 0.006 * t),
                      (cx + s * 0.06, 0.18), (cx + s * 0.02, 0.21)], **kw) for s in (-1, 1)]
    glow(cv, orb, rgb(glow_col), 10 + 2 * t, 0.7 + 0.12 * t)
    for c in claws:
        Part(c, "metal", p["trim"], bevel=6, strength=3).paint(cv)
    if element == "fire":
        Part(orb, "gem", orb_col, bevel=r * R * 0.8, outline=3).paint(cv)
        core = ellipse_mask(R, oc[0] - 0.01, oc[1] - 0.012, r * 0.45, r * 0.45)
        cv.add(rgb("#fff1a8"), core * 0.7)
        if t >= 3:
            for i in range(t - 1):
                a = -1.9 + i * 0.75
                fl = [(oc[0] + np.cos(a) * r * 0.8, oc[1] + np.sin(a) * r * 0.8),
                      (oc[0] + np.cos(a) * r * (1.6 + 0.08 * t), oc[1] + np.sin(a) * r * (1.6 + 0.08 * t)),
                      (oc[0] + np.cos(a + 0.35) * r * 0.9, oc[1] + np.sin(a + 0.35) * r * 0.9)]
                fm = poly_mask(R, fl)
                glow(cv, fm, rgb("#ff8a2a"), 3, 0.9)
                cv.add(rgb("#ffd070"), fm * 0.8)
    else:
        cr = [(oc[0], oc[1] - r * 1.35), (oc[0] + r * 0.7, oc[1] - r * 0.1), (oc[0] + r * 0.35, oc[1] + r * 1.0),
              (oc[0] - r * 0.35, oc[1] + r * 1.0), (oc[0] - r * 0.7, oc[1] - r * 0.1)]
        crystal = poly_mask(R, cr)
        Part(crystal, "gem", orb_col, bevel=r * R * 0.5, profile="ridge", outline=3, strength=5).paint(cv)
        if t >= 3:
            for i in range(t - 2):
                a = i * 2.4 + 0.5
                sparkle_x = oc[0] + np.cos(a) * r * 1.9
                sparkle_y = oc[1] + np.sin(a) * r * 1.9
                sh = poly_mask(R, [(sparkle_x, sparkle_y - 0.03), (sparkle_x + 0.012, sparkle_y), (sparkle_x, sparkle_y + 0.03),
                                    (sparkle_x - 0.012, sparkle_y)])
                glow(cv, sh, rgb(glow_col), 3, 0.8)
                cv.add(rgb("#e8fbff"), sh)
    cap = ellipse_mask(R, *_place([(cx, 0.96)], **kw)[0], 0.028, 0.028)
    Part(cap, "metal", p["trim"], bevel=5).paint(cv)
    return _finish(cv, t, seed)


def mace(t, seed):
    p = tier(t)
    kw = dict(scale=1.22)
    cx = 0.5
    haft = _pm([(cx - 0.026, 0.3), (cx + 0.026, 0.3), (cx + 0.026, 0.9), (cx - 0.026, 0.9)], **kw)
    hc = _place([(cx, 0.2)], **kw)[0]
    hr = 0.095 + 0.006 * t
    cv = background(t)
    halo(cv, t)
    head = ellipse_mask(R, hc[0], hc[1], hr, hr)
    flanges = np.zeros_like(head)
    nfl = 6 if t < 4 else 8
    for i in range(nfl):
        a = i / nfl * 2 * np.pi + 0.3
        ln = hr * (1.45 + 0.04 * t)
        pts = [(hc[0] + np.cos(a - 0.22) * hr * 0.6, hc[1] + np.sin(a - 0.22) * hr * 0.6),
               (hc[0] + np.cos(a) * ln, hc[1] + np.sin(a) * ln),
               (hc[0] + np.cos(a + 0.22) * hr * 0.6, hc[1] + np.sin(a + 0.22) * hr * 0.6)]
        flanges = np.maximum(flanges, poly_mask(R, pts))
    shadow(cv, np.maximum(head, haft))
    _grip_wrap(0.62, 0.9, cx, 0.03, t, seed, kw).paint(cv)
    Part(haft * (1 - _pm([(0, 0.62), (1, 0.62), (1, 1), (0, 1)], **kw)), "metal", p["trim"], bevel=5).paint(cv)
    if t >= 5:
        glow(cv, np.maximum(head, flanges), rgb(p["glow"]), 9, 0.6)
    Part(flanges, "metal", _metal_tint(t, dark=(t == 5)), bevel=6, profile="ridge", strength=4).paint(cv)
    Part(head, "metal", p["trim"] if t >= 4 else p["metal"], bevel=hr * R * 0.7, strength=3).paint(cv)
    if t >= 2:
        g = ellipse_mask(R, hc[0], hc[1], hr * 0.42, hr * 0.42)
        Part(g, "gem", "#f4f0d8" if t < 4 else p["gem"], bevel=6, outline=2.5).paint(cv)
    if t >= 3:
        cross = np.maximum(line_mask(R, [(hc[0], hc[1] - hr * 0.3), (hc[0], hc[1] + hr * 0.3)], 0.012),
                           line_mask(R, [(hc[0] - hr * 0.22, hc[1] - hr * 0.06), (hc[0] + hr * 0.22, hc[1] - hr * 0.06)], 0.012))
        cv.over(rgb("#fff6d8"), cross * 0.9)
    pc = _place([(cx, 0.93)], **kw)[0]
    Part(ellipse_mask(R, pc[0], pc[1], 0.033, 0.033), "metal", p["trim"], bevel=5).paint(cv)
    return _finish(cv, t, seed)


def warhammer(t, seed, spiked=False):
    p = tier(t)
    kw = dict(scale=1.18)
    cx = 0.5
    haft = _pm([(cx - 0.022, 0.2), (cx + 0.022, 0.2), (cx + 0.022, 0.95), (cx - 0.022, 0.95)], **kw)
    hw, hh = 0.17 + 0.008 * t, 0.075 + 0.004 * t
    y0 = 0.08
    if spiked:
        head_pts = [(cx - hw, y0 + 0.03), (cx - hw * 0.8, y0), (cx + hw * 0.8, y0), (cx + hw, y0 + 0.03),
                    (cx + hw, y0 + hh * 2 - 0.03), (cx + hw * 0.8, y0 + hh * 2), (cx - hw * 0.8, y0 + hh * 2), (cx - hw, y0 + hh * 2 - 0.03)]
    else:
        head_pts = [(cx - hw, y0), (cx + hw, y0), (cx + hw, y0 + hh * 2), (cx - hw, y0 + hh * 2)]
    head = _pm(head_pts, **kw)
    cv = background(t)
    halo(cv, t)
    shadow(cv, np.maximum(head, haft))
    wood = value_noise(R, 6, seed + 5, 2)
    Part(haft, "matte", "#5a3a22" if t < 6 else "#e8dcc0", bevel=6, tex=0.75 + 0.4 * wood, spec=0.2).paint(cv)
    _grip_wrap(0.7, 0.95, cx, 0.026, t, seed, kw).paint(cv)
    if t >= 5:
        glow(cv, head, rgb(RUNE[t]), 9, 0.55)
    if spiked or t >= 4:
        spikes = np.zeros_like(head)
        for i in range(3):
            yy = y0 + hh * (0.5 + 0.5 * i)
            for s in (-1, 1):
                spikes = np.maximum(spikes, _pm([(cx + s * hw, yy - 0.025), (cx + s * (hw + 0.06), yy), (cx + s * hw, yy + 0.025)], **kw))
        spikes = np.maximum(spikes, _pm([(cx - 0.03, y0), (cx, y0 - 0.07), (cx + 0.03, y0)], **kw))
        Part(spikes, "metal", p["trim"], bevel=4, profile="ridge").paint(cv)
    Part(head, "metal", _metal_tint(t, dark=(t == 5)), bevel=14, strength=3.5, gloss=45).paint(cv)
    for s in (-1, 1):
        band = _pm([(cx + s * hw * 0.55 - 0.02, y0), (cx + s * hw * 0.55 + 0.02, y0), (cx + s * hw * 0.55 + 0.02, y0 + hh * 2),
                    (cx + s * hw * 0.55 - 0.02, y0 + hh * 2)], **kw)
        Part(band, "metal", p["trim"], bevel=4, outline=2).paint(cv)
    if t >= 3:
        gc = _place([(cx, y0 + hh)], **kw)[0]
        Part(ellipse_mask(R, gc[0], gc[1], 0.03, 0.03), "gem", p["gem"], bevel=5, outline=2.5).paint(cv)
    if t >= 5:
        runes = _runes(y0 + 0.02, y0 + hh * 2 - 0.02, cx - hw * 0.78, t, kw, count=2, size=0.014)
        runes = np.maximum(runes, _runes(y0 + 0.02, y0 + hh * 2 - 0.02, cx + hw * 0.78, t, kw, count=2, size=0.014))
        glow(cv, runes, rgb(RUNE[t]), 3, 1.1)
        cv.over(rgb(RUNE[t]), runes)
    pc = _place([(cx, 0.965)], **kw)[0]
    Part(ellipse_mask(R, pc[0], pc[1], 0.032, 0.032), "metal", p["trim"], bevel=5).paint(cv)
    return _finish(cv, t, seed)


def shield(t, seed):
    p = tier(t)
    cx, top, bot = 0.5, 0.1, 0.92
    w = 0.34
    body = list(curve((cx - w, top + 0.04), (cx, top - 0.05), (cx + w, top + 0.04), 10)) + \
        list(curve((cx + w, top + 0.04), (cx + w * 1.02, 0.62), (cx, bot), 16))[1:] + \
        list(curve((cx, bot), (cx - w * 1.02, 0.62), (cx - w, top + 0.04), 16))[1:]
    outer = poly_mask(R, body)
    inner_pts = [(cx + (x - cx) * 0.8, top + 0.035 + (y - top) * 0.84) for x, y in body]
    inner = poly_mask(R, inner_pts)
    cv = background(t)
    halo(cv, t)
    shadow(cv, outer)
    if t >= 5:
        glow(cv, outer, rgb(p["glow"]), 10, 0.5)
    Part(outer, "metal", p["trim"] if t != 1 else "#7c6a58", bevel=10, strength=3).paint(cv)
    field = {1: "#6b4a2c", 2: "#3a5f96", 3: "#1c6f78", 4: "#7c1f38", 5: "#2a2530", 6: "#f2f4fa"}[t]
    kind = "matte" if t <= 2 else "metal"
    tex = 0.8 + 0.3 * value_noise(R, 8, seed, 2) if t == 1 else None
    Part(inner, kind, field, bevel=26, strength=1.6, outline=2.5, tex=tex, spec=0.2, gloss=25).paint(cv)
    if t == 1:
        for xx in (-0.12, 0.0, 0.12):
            plank = line_mask(R, [(cx + xx, top + 0.06), (cx + xx, bot - 0.1 + abs(xx) * -0.6)], 0.006)
            cv.over(rgb("#2a1a0e"), plank * inner * 0.7)
    if t >= 2:
        bc = (cx, 0.46)
        br = 0.07 + 0.008 * t
        boss = ellipse_mask(R, bc[0], bc[1], br, br)
        Part(boss, "metal", p["metal"] if t < 4 else p["trim"], bevel=br * R * 0.8, strength=2.5).paint(cv)
    if t >= 3:
        cross = np.maximum(poly_mask(R, [(cx - 0.02, top + 0.08), (cx + 0.02, top + 0.08), (cx + 0.02, bot - 0.1), (cx - 0.02, bot - 0.1)]),
                           poly_mask(R, [(cx - 0.24, 0.44), (cx + 0.24, 0.44), (cx + 0.24, 0.48), (cx - 0.24, 0.48)])) * inner
        cross = cross * (1 - ellipse_mask(R, cx, 0.46, 0.07 + 0.008 * t + 0.01, 0.07 + 0.008 * t + 0.01))
        Part(cross, "metal", p["trim"], bevel=4, outline=2).paint(cv)
    if t >= 4:
        g = ellipse_mask(R, cx, 0.46, 0.035, 0.035)
        Part(g, "gem", p["gem"], bevel=6, outline=2).paint(cv)
    if t >= 5:
        for a in range(4):
            ang = a * np.pi / 2 + np.pi / 4
            rc = (cx + np.cos(ang) * 0.17, 0.46 + np.sin(ang) * 0.19)
            rm = ellipse_mask(R, rc[0], rc[1], 0.016, 0.016)
            glow(cv, rm, rgb(RUNE[t]), 4, 1.0)
            cv.add(rgb(RUNE[t]), rm)
    rivets = np.zeros_like(outer)
    for x, y in body[::5]:
        rx, ry = cx + (x - cx) * 0.9, top + 0.018 + (y - top) * 0.92
        rivets = np.maximum(rivets, ellipse_mask(R, rx, ry, 0.012, 0.012))
    Part(rivets * outer, "metal", "#f0e6c8" if t >= 4 else "#c9ccd2", bevel=3, outline=0).paint(cv)
    return _finish(cv, t, seed)


def weapon_icon(kind, t, seed):
    if kind == "sword":
        return sword(t, seed)
    if kind == "greatsword":
        return sword(t, seed, two_handed=True)
    if kind == "greataxe":
        return greataxe(t, seed)
    if kind == "halberd":
        return greataxe(t, seed, spear=True)
    if kind == "dagger":
        return dagger(t, seed)
    if kind == "bow":
        return bow(t, seed)
    if kind == "staff_fire":
        return staff(t, seed, "fire")
    if kind == "staff_ice":
        return staff(t, seed, "ice")
    if kind == "mace":
        return mace(t, seed)
    if kind == "warhammer":
        return warhammer(t, seed)
    if kind == "maul":
        return warhammer(t, seed, spiked=True)
    if kind == "shield":
        return shield(t, seed)
    raise ValueError(kind)
