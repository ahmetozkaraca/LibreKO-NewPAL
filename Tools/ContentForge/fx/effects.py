"""Effect recipes: every original effect is composed here from the forge part builders."""

import zlib

from forge import (board, ground, particles, mesh, effect, ramp, m_mesh, weapon_frames,
                   t_glow, t_orb, t_flare, t_spark, t_ring, t_shock, t_impact, t_beam, t_chev_up, t_chev_down,
                   t_vortex, t_scorch, t_frostground, t_mist, t_smoke, t_shard, t_snow, t_bubble, t_mote, t_band,
                   t_flow, t_hex, t_streak, t_sigil, t_slash, t_glyph, t_flames, t_burst, t_bolts, t_puffs,
                   w_glow, w_spark, w_mote, w_shard, w_smoke, w_snow, w_bubble, w_ring, w_glyph, w_flames)

HIT_Y = 1.0
HEAD_Y = 2.1
ELEMENT_SCALE = 0.22

ELEMENT_PALETTE = {"fire": "fire", "frost": "frost", "storm": "storm", "venom": "venom"}


def lerp(a, b, t):
    return a + (b - a) * t


def angle_of(name):
    return (zlib.crc32(name.encode()) % 360) / 57.2958


def tier_tag(tier, plus):
    return f"{int(round(tier * 9))}{'p' if plus else ''}"


def gold_accent(y=HIT_Y, size=1.0, start=0.0):
    return [
        board(t_ring("gold"), 0.4 * size, life=0.05, fade_out=0.35, start=start, pos=(0, y, 0), grow=(6 * size, 6 * size), num=2),
        particles(w_mote(), count=10, plife=(0.5, 0.9), size=(0.08 * size, 0.16 * size), speed=2.8 * size, spread=180,
                  gravity=(0, 1.5, 0), centre=(0, y, 0), colors=ramp("gold"), start=start),
    ]


def sparks(palette, y, count, speed, size=(0.05, 0.1), plife=(0.25, 0.5), gravity=-9.0, start=0.0, spread=180.0,
           direction=(0, 1, 0)):
    return particles(w_spark(), count=count, plife=plife, size=size, speed=speed, spread=spread, direction=direction,
                     gravity=(0, gravity, 0), centre=(0, y, 0), colors=ramp(palette), start=start)


def strike(name, palette, tier, plus, style="slash"):
    grow = lerp(1.4, 2.6, tier)
    size = lerp(1.9, 3.0, tier)
    parts = [
        board(t_slash(style, palette), size, life=0.1, fade_out=0.22, pos=(0, HIT_Y, 0), grow=(grow, grow),
              angle=angle_of(name), num=2 if plus else 1),
        board(t_impact(palette), lerp(0.9, 1.5, tier), life=0.05, fade_out=0.16, pos=(0, HIT_Y, 0), grow=(3, 3)),
        board(t_glow(palette), lerp(1.2, 2.0, tier), life=0.04, fade_out=0.2, pos=(0, HIT_Y, 0)),
        sparks(palette, HIT_Y, int(lerp(10, 26, tier)), lerp(4.5, 8.0, tier)),
    ]
    if tier >= 0.35:
        parts.append(ground(t_shock(palette), 1.0, life=0.08, fade_out=0.3, grow=(lerp(5, 9, tier),) * 2))
    if tier >= 0.6:
        parts.append(board(t_flare(palette), lerp(1.8, 3.0, tier), life=0.06, fade_out=0.22, pos=(0, HIT_Y, 0), spin=2.0))
        parts.append(particles(w_glow(), count=12, plife=(0.5, 0.9), size=(0.12, 0.28), speed=1.2, spread=60,
                               gravity=(0, 2.0, 0), centre=(0, HIT_Y, 0), box=(0.3, 0.3, 0.3), colors=ramp(palette)))
    if tier >= 0.85:
        parts.append(board(t_slash("cross" if style != "cross" else "slash", palette), size * 1.2, life=0.08,
                           fade_out=0.25, start=0.08, pos=(0, HIT_Y, 0), grow=(grow, grow), angle=angle_of(name) + 1.2))
    if plus:
        parts += gold_accent()
    return effect(name, parts)


def projectile(name, palette, tier, plus, kind="orb", velocity=18.0):
    head = lerp(0.45, 0.8, tier)
    parts = [board(t_orb(palette), head, life=0.0, spin=3.0, num=2 if plus else 1),
             board(t_flare(palette), head * 2.2, life=0.0, spin=-2.2)]
    trail_tex = {"fire": w_flames(), "frost": w_shard(), "venom": w_bubble()}.get(palette, w_glow())
    atlas = (4, 4) if palette == "fire" else None
    if kind in ("arrow", "spear"):
        length = 1.6 if kind == "arrow" else lerp(2.2, 3.4, tier)
        width = 0.3 if kind == "arrow" else lerp(0.6, 0.9, tier)
        parts.insert(0, mesh(m_mesh("streak", t_streak(palette)), life=0.0, scale=(width, width, length)))
        parts[1] = board(t_orb(palette), head * (0.5 if kind == "arrow" else 1.0), life=0.0, spin=3.0)
        parts[2] = board(t_flare(palette), head * (1.0 if kind == "arrow" else 2.4), life=0.0, spin=-2.0)
    parts.append(particles(trail_tex, count=int(lerp(22, 44, tier)), plife=(0.25, 0.45),
                           size=(head * 0.2, head * 0.4) if kind == "arrow" else (head * 0.35, head * 0.7),
                           speed=0.4, burst=False, colors=ramp(palette),
                           atlas=atlas, fps=24.0 if atlas else 0.0, roll=2.0))
    parts.append(particles(w_spark(), count=int(lerp(10, 20, tier)), plife=(0.2, 0.35), size=(0.04, 0.09),
                           speed=1.2, burst=False, colors=ramp(palette)))
    if plus:
        parts.append(particles(w_mote(), count=14, plife=(0.3, 0.5), size=(0.06, 0.12), speed=0.6, burst=False,
                               colors=ramp("gold")))
    return effect(name, parts, velocity=velocity)


def explosion(name, palette, tier, plus, y=HIT_Y, scale=1.0):
    return effect(name, explosion_parts(palette, tier, plus, y, scale))


def explosion_parts(palette, tier, plus, y=HIT_Y, scale=1.0, start=0.0):
    s = lerp(1.0, 1.9, tier) * scale
    parts = [
        board(t_burst(palette), 2.4 * s, life=0.45, fade_out=0.12, pos=(0, y, 0), atlas=(4, 4), fps=34.0,
              num=2 if plus else 1),
        board(t_flare(palette), 2.8 * s, life=0.06, fade_out=0.24, pos=(0, y, 0), spin=1.5),
        sparks(palette, y, int(lerp(16, 34, tier)), 6.0 * s, size=(0.06 * s, 0.13 * s), plife=(0.35, 0.6), gravity=-7.0),
        ground(t_shock(palette), 1.2 * s, life=0.1, fade_out=0.35, grow=(9 * s, 9 * s)),
    ]
    if palette == "fire":
        parts.append(ground(t_scorch("ember"), 3.0 * s, life=0.4, fade_out=0.9))
        parts.append(particles(w_glow(), count=int(lerp(10, 22, tier)), plife=(0.8, 1.3), size=(0.08, 0.18), speed=1.8,
                               spread=50, gravity=(0, 1.2, 0), centre=(0, y, 0), box=(0.5 * s, 0.3, 0.5 * s),
                               colors=ramp("ember")))
    elif palette == "frost":
        parts.append(particles(w_shard(), count=int(lerp(10, 20, tier)), plife=(0.5, 0.8), size=(0.18 * s, 0.35 * s),
                               speed=5.0 * s, gravity=(0, -9, 0), centre=(0, y, 0), colors=ramp("frost"), roll=6.0))
        parts.append(ground(t_frostground("frost"), 3.0 * s, life=0.5, fade_out=0.8))
    elif palette == "storm":
        parts.append(board(t_bolts("storm"), (1.4 * s, 5.0 * s), life=0.28, fade_out=0.1, pos=(0, y + 1.8 * s, 0),
                           atlas=(4, 2), fps=28.0, wrap=True))
    elif palette == "venom":
        parts.append(particles(w_bubble(), count=16, plife=(0.6, 1.1), size=(0.12, 0.3), speed=1.2, spread=70,
                               gravity=(0, 1.0, 0), centre=(0, y - 0.3, 0), box=(0.5, 0.2, 0.5), colors=ramp("venom")))
        parts.append(board(t_puffs("venom"), 2.2 * s, life=0.6, fade_out=0.4, pos=(0, y, 0), atlas=(4, 4), fps=24.0))
    if plus:
        parts += gold_accent(y, s)
    for p in parts:
        p["startTime"] = round(p["startTime"] + start, 3)
    return parts


def lightning(name, tier, plus):
    s = lerp(1.0, 1.8, tier)
    parts = [
        board(t_bolts("storm"), (1.6 * s, 7.0 * s), life=0.35, fade_out=0.12, pos=(0, 3.4 * s, 0), atlas=(4, 2),
              fps=26.0, wrap=True, num=2 if plus else 1),
        board(t_flare("storm"), 3.0 * s, life=0.08, fade_out=0.25, pos=(0, HIT_Y, 0), spin=2.5),
        board(t_glow("storm"), 2.4 * s, life=0.1, fade_out=0.35, pos=(0, HIT_Y, 0)),
        sparks("storm", HIT_Y, int(lerp(14, 30, tier)), 7.0 * s, plife=(0.25, 0.45), gravity=-6.0),
        ground(t_shock("storm"), 1.0, life=0.08, fade_out=0.3, grow=(8 * s, 8 * s)),
    ]
    if tier > 0.5:
        parts.append(board(t_bolts("storm"), (1.2 * s, 6.0 * s), life=0.25, fade_out=0.12, start=0.12,
                           pos=(0.4, 3.0 * s, 0), atlas=(4, 2), fps=30.0, wrap=True, angle=0.2))
    if plus:
        parts += gold_accent()
    return effect(name, parts)


def cast_charge(name, palette, sigil, tier=0.0):
    size = lerp(1.6, 2.4, tier)
    return effect(name, [
        ground(t_sigil(sigil, palette), size, life=0.0, fade_in=0.25, spin=1.1),
        ground(t_glow(palette), size * 1.3, life=0.0, fade_in=0.3),
        particles(w_mote(), count=int(lerp(16, 30, tier)), plife=(0.7, 1.1), size=(0.06, 0.13), speed=1.0, spread=12,
                  box=(size * 0.35, 0.0, size * 0.35), burst=False, colors=ramp(palette), gravity=(0, 0.8, 0)),
        board(t_glow(palette), 0.9, life=0.0, fade_in=0.3, pos=(0, 1.1, 0)),
        mesh(m_mesh("cylinder", t_band(palette)), life=0.0, fade_in=0.4, scale=(size * 0.4, 0.4 + 0.5 * tier, size * 0.4),
             uv_move=(0.35, 0.0), spin=(0, 1.5, 0)) if tier > 0.0 else None,
    ])


def glyph_parts(glyph, palette, rim, y=HEAD_Y, rise=0.5, size=0.8, start=0.1):
    if glyph is None:
        return []
    tex = t_chev_up(palette) if glyph == "up" else t_chev_down(palette) if glyph == "down" else t_glyph(glyph, palette, rim)
    return [board(tex, size, life=0.7, fade_in=0.15, fade_out=0.5, start=start, pos=(0, y, 0), vel=(0, rise, 0))]


def buff(name, palette, sigil, tier, plus, glyph="up", party=False, dome=None):
    s = lerp(1.0, 1.5, tier)
    parts = [
        ground(t_sigil(sigil, palette), 2.6 * s, life=0.9, fade_in=0.12, fade_out=0.6, spin=1.4, num=2 if plus else 1),
        ground(t_glow(palette), 3.0 * s, life=0.5, fade_in=0.1, fade_out=0.6),
        ground(t_shock(palette), 0.8, life=0.12, fade_out=0.5, grow=(6 * s, 6 * s)),
        board(t_beam(palette), (1.8 * s, 3.4 * s), life=0.3, fade_in=0.1, fade_out=0.6, pos=(0, 1.5 * s, 0)),
        mesh(m_mesh("cylinder", t_band(palette)), life=0.45, fade_in=0.1, fade_out=0.5, scale=(0.8 * s, 0.6, 0.8 * s),
             vel=(0, 0.9, 0), scale_vel=(0.12, 1.4, 0.12), uv_move=(0.3, 0)),
        particles(w_mote(), count=int(lerp(16, 34, tier)), plife=(0.8, 1.3), size=(0.07, 0.15), speed=1.4, spread=15,
                  box=(0.6 * s, 0.0, 0.6 * s), gravity=(0, 0.6, 0), colors=ramp(palette)),
    ]
    parts += glyph_parts(glyph, palette, "white" if palette != "white" else "gold", size=0.95)
    if tier >= 0.6:
        parts.append(board(t_flare(palette), 2.2 * s, life=0.08, fade_out=0.4, pos=(0, 1.2, 0), spin=1.0))
    if dome:
        parts.append(mesh(m_mesh("dome", t_hex(dome)), life=0.9, fade_in=0.15, fade_out=0.6, scale=(1.1 * s, 1.5 * s, 1.1 * s),
                          scale_vel=(0.05, 0.05, 0.05), spin=(0, 0.6, 0)))
    if party:
        parts.append(ground(t_ring(palette), 1.0, life=0.2, fade_out=0.6, grow=(22, 22)))
    if plus:
        parts += gold_accent(1.2, s)
    return effect(name, parts)


def curse(name, palette, sigil, tier, glyph, extra=None):
    s = lerp(1.0, 1.4, tier)
    parts = [
        board(t_sigil(sigil, palette), 1.5 * s, life=0.5, fade_in=0.1, fade_out=0.4, pos=(0, 2.8, 0), vel=(0, -1.6, 0),
              spin=2.0),
        board(t_glow(palette), 1.8 * s, life=0.1, fade_out=0.5, start=0.45, pos=(0, 1.3, 0)),
        ground(t_sigil(sigil, palette), 2.6 * s, life=0.7, fade_in=0.2, fade_out=0.6, start=0.3, spin=-1.0),
        particles(t_smoke("shadow"), count=10, plife=(0.7, 1.1), size=(0.4, 0.8), speed=0.5, spread=60,
                  direction=(0, -1, 0), centre=(0, 1.5, 0), box=(0.4, 0.4, 0.4), add=False, size_vel=(0.5, 0.5),
                  colors=[[1, 1, 1, 0], [1, 1, 1, 0.55], [1, 1, 1, 0.35], [1, 1, 1, 0]]),
        particles(w_mote(), count=int(lerp(14, 26, tier)), plife=(0.6, 1.0), size=(0.06, 0.13), speed=1.0,
                  direction=(0, -1, 0), spread=40, gravity=(0, -1.5, 0), centre=(0, 2.0, 0), box=(0.4, 0.3, 0.4),
                  colors=ramp(palette)),
    ]
    parts += glyph_parts(glyph, palette, "shadow", y=1.4, rise=-0.2, size=1.05, start=0.35)
    if extra:
        parts += extra
    return effect(name, parts)


def curse_strike(name, palette, sigil, glyph, tier, strike_palette="steel", style="slash", extra=None):
    parts = [
        board(t_slash(style, strike_palette), lerp(1.5, 2.2, tier), life=0.1, fade_out=0.2, pos=(0, HIT_Y, 0),
              grow=(1.5, 1.5), angle=angle_of(name)),
        board(t_impact(palette), 1.0, life=0.05, fade_out=0.16, pos=(0, HIT_Y, 0), grow=(3, 3)),
        sparks(palette, HIT_Y, 14, 5.0),
        ground(t_sigil(sigil, palette), 2.4, life=0.6, fade_in=0.1, fade_out=0.5, start=0.12, spin=-1.2),
        board(t_glow(palette), 1.8, life=0.08, fade_out=0.45, start=0.1, pos=(0, HIT_Y, 0)),
        particles(w_mote(), count=14, plife=(0.6, 1.0), size=(0.06, 0.13), speed=1.0, direction=(0, -1, 0), spread=40,
                  gravity=(0, -1.5, 0), centre=(0, 2.0, 0), box=(0.4, 0.3, 0.4), colors=ramp(palette), start=0.1),
    ]
    parts += glyph_parts(glyph, palette, "shadow", y=1.6, rise=0.2, size=1.1, start=0.18)
    if extra:
        parts += extra
    return effect(name, parts)


def heal(name, tier, plus, style="renew", palette="heal"):
    s = lerp(1.0, 1.5, tier)
    parts = [
        board(t_beam(palette), (2.0 * s, 4.0 * s), life=0.45, fade_in=0.12, fade_out=0.6, pos=(0, 1.8 * s, 0),
              num=2 if plus else 1),
        ground(t_sigil("heal", palette), 2.6 * s, life=0.8, fade_in=0.15, fade_out=0.6, spin=0.9),
        ground(t_glow(palette), 3.0 * s, life=0.5, fade_in=0.15, fade_out=0.6),
        particles(w_glyph("petal"), count=int(lerp(14, 30, tier)), plife=(0.9, 1.4), size=(0.16, 0.3), speed=1.3,
                  spread=35, box=(0.6 * s, 0.0, 0.6 * s), gravity=(0, 0.7, 0), colors=ramp(palette), roll=3.0),
        particles(w_mote(), count=int(lerp(10, 22, tier)), plife=(0.7, 1.2), size=(0.06, 0.12), speed=1.8, spread=25,
                  box=(0.5, 0.2, 0.5), centre=(0, 0.5, 0), colors=ramp("holy")),
    ]
    if style in ("greater", "revive"):
        parts.append(mesh(m_mesh("cylinder", t_flow(palette)), life=0.8, fade_in=0.2, fade_out=0.6,
                          scale=(0.9 * s, 3.2 * s, 0.9 * s), uv_move=(0.0, -1.2), spin=(0, 1.0, 0)))
        parts.append(board(t_flare("holy"), 2.6 * s, life=0.1, fade_out=0.4, pos=(0, 1.3, 0), spin=1.2))
    if style == "revive":
        parts.append(board(t_beam("holy"), (2.2, 9.0), life=0.9, fade_in=0.2, fade_out=0.8, pos=(0, 4.5, 0)))
        parts.append(particles(w_glyph("petal"), count=30, plife=(1.4, 2.0), size=(0.15, 0.28), speed=0.6,
                               direction=(0, -1, 0), spread=30, centre=(0, 4.0, 0), box=(1.0, 0.5, 1.0),
                               gravity=(0, -0.6, 0), colors=ramp("holy"), roll=2.0))
    if style == "party":
        parts.append(ground(t_ring(palette), 1.0, life=0.2, fade_out=0.6, grow=(18, 18)))
    if plus:
        parts += gold_accent(1.2, s)
    return effect(name, parts)


def holy_strike(name, tier, plus):
    s = lerp(1.0, 1.7, tier)
    parts = [
        board(t_slash("thrust", "holy"), 1.9 * s, life=0.1, fade_out=0.22, pos=(0, HIT_Y, 0), grow=(1.8, 1.8),
              angle=angle_of(name), num=2 if plus else 1),
        board(t_impact("holy"), 1.1 * s, life=0.05, fade_out=0.18, pos=(0, HIT_Y, 0), grow=(3, 3)),
        sparks("holy", HIT_Y, int(lerp(12, 26, tier)), 5.0),
        particles(w_glyph("petal"), count=8, plife=(0.6, 0.9), size=(0.1, 0.18), speed=2.0, direction=(0, 1, 0),
                  spread=50, centre=(0, HIT_Y, 0), gravity=(0, 1.0, 0), colors=ramp("heal"), roll=3.0),
    ]
    if tier >= 0.4:
        parts.append(board(t_beam("holy"), (1.2 * s, 5.0 * s), life=0.2, fade_out=0.35, pos=(0, 2.5 * s, 0)))
        parts.append(ground(t_sigil("holy", "holy"), 2.0 * s, life=0.3, fade_out=0.5, spin=1.5))
    if tier >= 0.75:
        parts.append(board(t_flare("holy"), 3.0 * s, life=0.08, fade_out=0.3, pos=(0, HIT_Y, 0), spin=1.8))
        parts.append(ground(t_shock("holy"), 1.0, life=0.1, fade_out=0.35, grow=(10, 10)))
    if plus:
        parts += gold_accent()
    return effect(name, parts)


def fire_field(name, radius, tier):
    d = radius * 2
    return effect(name, [
        ground(t_scorch("ember"), d, life=1.2, fade_in=0.2, fade_out=0.8),
        ground(t_ring("fire"), d, life=1.2, fade_in=0.2, fade_out=0.8, spin=0.4),
        particles(w_flames(), count=int(24 + radius * 4), plife=(0.6, 1.0), size=(1.6, 3.2), speed=0.8, spread=10,
                  box=(radius * 0.75, 0.0, radius * 0.75), centre=(0, 0.5, 0), burst=False, window=1.4,
                  colors=ramp("fire", alpha=(0.0, 0.9, 0.8, 0.5, 0.0)), atlas=(4, 4), fps=20.0),
        particles(w_glow(), count=int(14 + radius * 2), plife=(1.0, 1.6), size=(0.07, 0.16), speed=2.0, spread=25,
                  box=(radius * 0.7, 0.2, radius * 0.7), gravity=(0, 1.0, 0), burst=False, window=1.4,
                  colors=ramp("ember")),
        particles(t_smoke("ash"), count=10, plife=(1.2, 1.8), size=(1.2, 2.2), speed=1.0, spread=15,
                  box=(radius * 0.6, 0.0, radius * 0.6), centre=(0, 1.5, 0), add=False, burst=False, window=1.2,
                  size_vel=(0.8, 0.8), colors=[[1, 1, 1, 0], [1, 1, 1, 0.35], [1, 1, 1, 0.2], [1, 1, 1, 0]]),
    ])


def frost_field(name, radius, tier, blizzard=False):
    d = radius * 2
    parts = [
        ground(t_frostground("frost"), d, life=1.3, fade_in=0.25, fade_out=0.7),
        ground(t_ring("frost"), d, life=1.3, fade_in=0.2, fade_out=0.7, spin=-0.3),
        particles(t_mist("frost"), count=12, plife=(1.4, 2.0), size=(2.0, 3.6), speed=0.3, spread=90,
                  box=(radius * 0.7, 0.0, radius * 0.7), centre=(0, 0.4, 0), burst=False, window=1.2,
                  colors=[[1, 1, 1, 0], [1, 1, 1, 0.85], [1, 1, 1, 0.6], [1, 1, 1, 0]]),
        particles(w_snow(), count=int(16 + radius * 2), plife=(1.2, 1.8), size=(0.12, 0.26), speed=0.6, spread=40,
                  box=(radius * 0.7, 0.3, radius * 0.7), gravity=(0, 0.4, 0), burst=False, window=1.3,
                  colors=ramp("frost"), roll=1.5),
    ]
    if blizzard:
        parts.append(particles(w_shard(), count=int(30 + radius * 3), plife=(0.6, 0.8), size=(0.25, 0.5), speed=9.0,
                               direction=(0.25, -1, 0), spread=6, box=(radius * 0.75, 0.5, radius * 0.75),
                               centre=(0, 6.5, 0), burst=False, window=1.4, colors=ramp("frost"), roll=4.0))
        parts.append(particles(w_ring(), count=16, plife=(0.4, 0.6), size=(0.3, 0.5), speed=0.0, spread=0,
                               box=(radius * 0.7, 0.0, radius * 0.7), centre=(0, 0.1, 0), burst=False, window=1.4,
                               size_vel=(2.0, 2.0), colors=ramp("frost"), flat=True))
    return effect(name, parts)


def fog_field(name, radius):
    d = radius * 2
    return effect(name, [
        ground(t_sigil("arcane", "arcane"), d * 0.8, life=1.2, fade_in=0.3, fade_out=0.7, spin=0.5),
        particles(t_mist("arcane"), count=18, plife=(1.5, 2.2), size=(2.4, 4.2), speed=0.3, spread=90,
                  box=(radius * 0.75, 0.3, radius * 0.75), centre=(0, 0.8, 0), burst=False, window=1.4,
                  colors=[[1, 1, 1, 0], [1, 1, 1, 0.9], [1, 1, 1, 0.65], [1, 1, 1, 0]]),
        particles(w_mote(), count=20, plife=(1.0, 1.6), size=(0.08, 0.16), speed=0.5, spread=90,
                  box=(radius * 0.7, 0.8, radius * 0.7), centre=(0, 1.0, 0), burst=False, window=1.4,
                  colors=ramp("arcane")),
        particles(w_glyph("eye"), count=6, plife=(1.0, 1.4), size=(0.4, 0.6), speed=0.3,
                  box=(radius * 0.5, 0.3, radius * 0.5), centre=(0, 1.8, 0), burst=False, window=1.2,
                  colors=ramp("arcane", alpha=(0.0, 0.7, 0.7, 0.4, 0.0))),
    ])


def meteor(name, radius, tier):
    fall = 0.55
    height = 14.0
    parts = [
        board(t_orb("fire"), 2.2, life=fall, pos=(3.0, height, 0), vel=(-3.0 / fall, -height / fall, 0), spin=4.0),
        board(t_flare("fire"), 4.5, life=fall, pos=(3.0, height, 0), vel=(-3.0 / fall, -height / fall, 0), spin=-3.0),
        particles(w_flames(), count=40, plife=(0.3, 0.5), size=(0.8, 1.5), speed=0.3, burst=False, window=fall,
                  pos=(3.0, height, 0), vel=(-3.0 / fall, -height / fall, 0), colors=ramp("fire"), atlas=(4, 4), fps=24.0),
    ]
    parts += explosion_parts("fire", 1.0, False, y=0.8, scale=1.8, start=fall)
    parts.append(ground(t_scorch("ember"), radius * 1.6, life=0.8, fade_out=0.8, start=fall))
    return effect(name, parts)


def sanctuary(name, radius, tier, plus):
    d = radius * 2
    parts = [
        ground(t_sigil("holy", "holy"), d, life=1.4, fade_in=0.3, fade_out=0.7, spin=0.4, num=2 if plus else 1),
        ground(t_sigil("heal", "heal"), d * 0.6, life=1.4, fade_in=0.3, fade_out=0.7, spin=-0.6),
        mesh(m_mesh("cylinder", t_band("holy")), life=1.2, fade_in=0.3, fade_out=0.6, scale=(radius, 1.4, radius),
             uv_move=(0.15, 0.0)),
        particles(w_glyph("petal"), count=int(20 + radius * 3), plife=(1.2, 1.8), size=(0.12, 0.24), speed=1.0,
                  spread=30, box=(radius * 0.7, 0.0, radius * 0.7), gravity=(0, 0.5, 0), burst=False, window=1.4,
                  colors=ramp("heal"), roll=2.0),
        particles(w_mote(), count=24, plife=(1.0, 1.4), size=(0.07, 0.14), speed=1.6, spread=15,
                  box=(radius * 0.8, 0.0, radius * 0.8), burst=False, window=1.4, colors=ramp("holy")),
    ]
    if plus:
        parts += gold_accent(0.5, 2.0)
    return effect(name, parts)


def frost_ring(name, radius):
    return effect(name, [
        board(t_flare("frost"), 3.0, life=0.08, fade_out=0.3, pos=(0, 1.0, 0), spin=1.5),
        ground(t_shock("frost"), 1.0, life=0.12, fade_out=0.45, grow=(radius * 4.5, radius * 4.5)),
        ground(t_frostground("frost"), radius * 2.2, life=0.6, fade_in=0.1, fade_out=0.8),
        particles(w_shard(), count=36, plife=(0.5, 0.8), size=(0.3, 0.6), speed=radius * 1.8, direction=(0, 0.15, 1),
                  spread=180, centre=(0, 0.6, 0), gravity=(0, -3, 0), colors=ramp("frost"), roll=5.0),
        particles(t_mist("frost"), count=10, plife=(0.8, 1.2), size=(1.5, 2.8), speed=3.0, direction=(0, 0, 1),
                  spread=180, centre=(0, 0.3, 0), colors=[[1, 1, 1, 0], [1, 1, 1, 0.5], [1, 1, 1, 0]]),
    ], life=1.4)


def dash(name, palette, smoke_palette="ash"):
    return effect(name, [
        board(t_glow(palette), 1.6, life=0.1, fade_out=0.3, pos=(0, 1.0, 0)),
        ground(t_shock(palette), 0.8, life=0.1, fade_out=0.4, grow=(6, 6)),
        particles(t_puffs(smoke_palette), count=10, plife=(0.6, 0.9), size=(0.6, 1.1), speed=2.5, direction=(0, 0.2, 1),
                  spread=180, centre=(0, 0.3, 0), add=False, atlas=(4, 4), fps=18.0,
                  colors=[[1, 1, 1, 0.0], [1, 1, 1, 0.7], [1, 1, 1, 0.4], [1, 1, 1, 0.0]]),
        particles(w_spark(), count=18, plife=(0.3, 0.5), size=(0.05, 0.1), speed=5.0, spread=180,
                  centre=(0, 0.8, 0), colors=ramp(palette)),
    ], life=1.2)


def stealth(name, big=False):
    s = 1.5 if big else 1.0
    return effect(name, [
        particles(t_puffs("shadow"), count=int(14 * s), plife=(0.8, 1.2), size=(0.9 * s, 1.6 * s), speed=1.4,
                  spread=180, centre=(0, 0.9, 0), box=(0.3, 0.6, 0.3), add=False, atlas=(4, 4), fps=14.0,
                  colors=[[1, 1, 1, 0.0], [1, 1, 1, 0.85], [1, 1, 1, 0.5], [1, 1, 1, 0.0]]),
        particles(w_mote(), count=int(16 * s), plife=(0.6, 1.0), size=(0.06, 0.12), speed=1.6, spread=180,
                  centre=(0, 1.0, 0), box=(0.4, 0.6, 0.4), colors=ramp("arcane")),
        ground(t_sigil("arcane", "shadow"), 2.0 * s, life=0.4, fade_in=0.1, fade_out=0.5, spin=-2.0, add=False),
    ], life=1.6)


def blink(name):
    return effect(name, [
        board(t_flare("arcane"), 2.6, life=0.06, fade_out=0.3, pos=(0, 1.0, 0), spin=2.0),
        board(t_glow("arcane"), 2.0, life=0.1, fade_out=0.35, pos=(0, 1.0, 0)),
        ground(t_sigil("arcane", "arcane"), 2.2, life=0.3, fade_out=0.5, spin=3.0),
        particles(w_mote(), count=26, plife=(0.5, 0.9), size=(0.07, 0.14), speed=2.5, spread=180,
                  centre=(0, 1.0, 0), box=(0.3, 0.7, 0.3), colors=ramp("arcane")),
    ], life=1.2)


def drain(name, tier, plus):
    parts = [
        particles(w_glyph("drop"), count=int(lerp(12, 22, tier)), plife=(0.6, 0.9), size=(0.1, 0.2), speed=1.8,
                  gather=True, box=(1.4, 0.8, 1.4), centre=(0, 1.0, 0), gather_point=(0, 0, 0),
                  colors=ramp("blood")),
        board(t_glow("blood"), 1.8, life=0.4, fade_in=0.2, fade_out=0.5, pos=(0, 1.0, 0)),
        ground(t_sigil("curse", "blood"), 2.0, life=0.7, fade_in=0.15, fade_out=0.5, spin=1.5),
    ]
    parts += glyph_parts("up", "blood", "white")
    if plus:
        parts += gold_accent(1.2)
    return effect(name, parts)


def gate(name):
    return effect(name, [
        ground(t_vortex("arcane"), 3.0, life=1.2, fade_in=0.3, fade_out=0.5, spin=4.0),
        mesh(m_mesh("cone", t_flow("arcane")), life=1.0, fade_in=0.3, fade_out=0.5, scale=(1.2, 2.8, 1.2),
             spin=(0, 3.0, 0), uv_move=(0, -1.5)),
        particles(w_mote(), count=36, plife=(0.7, 1.0), size=(0.07, 0.14), speed=2.0, gather=True,
                  box=(1.6, 1.2, 1.6), centre=(0, 1.2, 0), gather_point=(0, 0, 0), colors=ramp("arcane")),
        board(t_flare("arcane"), 3.0, life=0.1, fade_out=0.4, start=1.1, pos=(0, 1.0, 0), spin=2.0),
    ])


def cleanse(name):
    return effect(name, [
        board(t_beam("white"), (1.4, 4.0), life=0.4, fade_in=0.1, fade_out=0.6, pos=(0, 1.8, 0)),
        ground(t_sigil("holy", "white"), 2.2, life=0.6, fade_in=0.1, fade_out=0.5, spin=1.5),
        particles(t_smoke("shadow"), count=10, plife=(0.6, 1.0), size=(0.4, 0.7), speed=1.5, direction=(0, 1, 0),
                  spread=60, centre=(0, 1.0, 0), box=(0.3, 0.5, 0.3), add=False, size_vel=(0.4, 0.4),
                  colors=[[1, 1, 1, 0], [1, 1, 1, 0.5], [1, 1, 1, 0]]),
        particles(w_mote(), count=24, plife=(0.8, 1.2), size=(0.07, 0.14), speed=1.8, spread=20,
                  box=(0.6, 0.0, 0.6), colors=ramp("white")),
    ])


def shield_dome(name, palette, tier, plus, full=False, life=1.4):
    s = lerp(1.0, 1.3, tier)
    geometry = "sphere" if full else "dome"
    parts = [
        mesh(m_mesh(geometry, t_hex(palette)), life=life, fade_in=0.15, fade_out=0.6, scale=(1.2 * s, 1.9 * s if not full else 1.2 * s, 1.2 * s),
             pos=(0, 0 if not full else 1.0, 0), spin=(0, 0.5, 0), uv_move=(0.1, 0.0)),
        board(t_flare(palette), 2.4 * s, life=0.08, fade_out=0.4, pos=(0, 1.1, 0), spin=1.0, num=2 if plus else 1),
        ground(t_sigil("war" if palette in ("steel", "ember") else "holy" if palette in ("holy", "gold") else "arcane", palette),
               2.8 * s, life=life, fade_in=0.15, fade_out=0.6, spin=0.8),
        particles(w_mote(), count=20, plife=(0.8, 1.2), size=(0.07, 0.14), speed=1.2, spread=20, box=(0.9, 0.0, 0.9),
                  colors=ramp(palette)),
    ]
    if plus:
        parts += gold_accent(1.2, s)
    return effect(name, parts)


def ice_block(name):
    return effect(name, [
        mesh(m_mesh("sphere", t_hex("frost")), life=2.6, fade_in=0.2, fade_out=0.4, scale=(0.9, 1.3, 0.9), pos=(0, 1.0, 0),
             spin=(0, 0.3, 0)),
        board(t_glow("frost"), 2.6, life=2.6, fade_in=0.2, fade_out=0.4, pos=(0, 1.0, 0)),
        particles(w_shard(), count=18, plife=(0.8, 1.2), size=(0.2, 0.45), speed=0.4, spread=180, centre=(0, 1.0, 0),
                  box=(0.7, 1.0, 0.7), burst=False, window=2.4, colors=ramp("frost"), roll=1.0),
        ground(t_frostground("frost"), 3.0, life=2.6, fade_in=0.2, fade_out=0.4),
    ], life=3.0)


def elemental_hit(element):
    palette = ELEMENT_PALETTE[element]
    k = 1.0 / ELEMENT_SCALE
    parts = [
        board(t_burst(palette), 1.4 * k, life=0.3, fade_out=0.1, atlas=(4, 4), fps=48.0),
        board(t_flare(palette), 1.6 * k, life=0.05, fade_out=0.18, spin=2.0),
        particles(w_spark(), count=14, plife=(0.25, 0.4), size=(0.05 * k, 0.1 * k), speed=5.0 * k, spread=180,
                  gravity=(0, -8, 0), colors=ramp(palette)),
    ]
    if element == "storm":
        parts.append(board(t_bolts("storm"), (0.9 * k, 1.8 * k), life=0.18, fade_out=0.08, atlas=(4, 2), fps=30.0,
                           wrap=True))
    return parts


def weapon_glow(element):
    palette = ELEMENT_PALETTE[element]
    return [board(None, 0.6, life=0.0, textures=weapon_frames(palette), fps=10.0, wrap=True),
            board(t_glow(palette), 0.9, life=0.0)]


def weapon_tail(element):
    palette = ELEMENT_PALETTE[element]
    tex = {"fire": w_flames(), "frost": w_snow(), "venom": w_bubble()}.get(element, w_spark())
    atlas = (4, 4) if element == "fire" else None
    return [particles(tex, count=10, plife=(0.4, 0.7), size=(0.04, 0.09), speed=0.25, spread=60, burst=False,
                      gravity=(0, 0.3 if element != "frost" else -0.2, 0), colors=ramp(palette), atlas=atlas,
                      fps=24.0 if atlas else 0.0, roll=2.0)]
