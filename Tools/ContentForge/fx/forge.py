"""Registries for textures, meshes and effects, and the part builders of the fx JSON schema."""

import math

import numpy as np

import texgen as tg
import meshgen as mg

BOARD = 256
SMALL = 128
LARGE = 512
CELL = 128


class Registry:
    def __init__(self):
        self.textures = {}
        self.meshes = {}
        self.effects = {}

    def tex(self, stem, make):
        if stem not in self.textures:
            self.textures[stem] = make
        return stem

    def mesh(self, stem, geometry, tex, color=(1.0, 1.0, 1.0, 1.0)):
        if stem not in self.meshes:
            self.meshes[stem] = (geometry, tex, color)
        return stem

    def effect(self, name, definition):
        if name in self.effects and self.effects[name] != definition:
            raise ValueError(f"effect {name} defined twice with different content")
        self.effects[name] = definition
        return name


R = Registry()


def colored(shape, palette, n, make, gamma=1.0, hot=1.0):
    return R.tex(f"o_{shape}_{palette}", lambda: tg.colorize(make(n), palette, gamma, hot))


def plain(shape, n, make):
    return R.tex(f"o_{shape}_w", lambda: tg.white(make(n)))


def t_glow(p): return colored("glow", p, SMALL, tg.glow)
def t_orb(p): return colored("orb", p, SMALL, tg.orb, hot=1.1)
def t_flare(p): return colored("flare", p, BOARD, lambda n: tg.flare(n, 12, 11))
def t_spark(p): return colored("spark", p, SMALL, tg.spark)
def t_ring(p): return colored("ring", p, BOARD, tg.ring)
def t_shock(p): return colored("shock", p, BOARD, lambda n: tg.shock(n, 5), hot=0.82)
def t_impact(p): return colored("impact", p, BOARD, lambda n: tg.impact(n, 21))
def t_beam(p): return colored("beam", p, BOARD, lambda n: tg.beam(n, 31))
def t_chev_up(p): return colored("chevup", p, SMALL, tg.chevrons)
def t_chev_down(p): return colored("chevdown", p, SMALL, lambda n: tg.chevrons(n, up=False))
def t_vortex(p): return colored("vortex", p, BOARD, lambda n: tg.vortex(n, 3, 41))
def t_scorch(p): return colored("scorch", p, BOARD, lambda n: tg.scorch(n, 51), gamma=1.2)
def t_frostground(p): return colored("frostground", p, LARGE, lambda n: tg.frost_ground(n, 61))
def t_mist(p): return colored("mist", p, BOARD, lambda n: tg.mist(n, 71), gamma=1.3)
def t_smoke(p): return colored("smoke", p, SMALL, lambda n: tg.smoke(n, 81))
def t_shard(p): return colored("shard", p, SMALL, tg.shard)
def t_snow(p): return colored("snowflake", p, SMALL, tg.snowflake)
def t_bubble(p): return colored("bubble", p, SMALL, tg.bubble)
def t_mote(p): return colored("mote", p, SMALL, tg.mote)
def t_band(p): return colored("band", p, SMALL, tg.band, hot=0.85)
def t_flow(p): return colored("flow", p, BOARD, lambda n: tg.flow(n, 91), hot=0.85)
def t_hex(p): return colored("hexgrid", p, BOARD, tg.hexgrid, hot=0.9)
def t_streak(p): return colored("streak", p, SMALL, tg.streak)


def t_sigil(kind, p):
    return R.tex(f"o_sigil_{kind}_{p}", lambda: tg.colorize(tg.sigil(LARGE, kind, 101), p, 1.0, 1.0))


def t_slash(kind, p):
    return R.tex(f"o_slash_{kind}_{p}", lambda: tg.colorize(tg.slash(BOARD, kind), p, 1.0, 1.1))


def t_glyph(kind, fill, rim):
    return R.tex(f"o_glyph_{kind}_{fill}_{rim}", lambda: tg.glyph_tex(BOARD, kind, fill, rim))


def t_flames(p):
    return R.tex(f"o_flames_{p}", lambda: tg.colorize(tg.sheet(tg.flame_frames(CELL, 16, 7), 4, 4), p, 1.0, 1.2))


def t_burst(p):
    return R.tex(f"o_burst_{p}", lambda: tg.colorize(tg.sheet(tg.burst_frames(CELL, 16, 9), 4, 4), p, 1.0, 1.15))


def t_bolts(p):
    return R.tex(f"o_bolts_{p}", lambda: tg.colorize(tg.sheet(tg.bolt_frames(CELL * 2, 8, 13), 4, 2), p, 1.0, 1.2))


def t_puffs(p):
    return R.tex(f"o_puffs_{p}", lambda: tg.colorize(tg.sheet(tg.smoke_frames(CELL, 16, 17), 4, 4), p, 1.0))


def w_glow(): return plain("glow", SMALL, tg.glow)
def w_spark(): return plain("spark", SMALL, tg.spark)
def w_mote(): return plain("mote", SMALL, tg.mote)
def w_shard(): return plain("shard", SMALL, tg.shard)
def w_smoke(): return plain("smoke", SMALL, lambda n: tg.smoke(n, 81))
def w_snow(): return plain("snowflake", SMALL, tg.snowflake)
def w_bubble(): return plain("bubble", SMALL, tg.bubble)
def w_ring(): return plain("ring", SMALL, lambda n: tg.ring(n, 0.8, 0.06))


def w_glyph(kind):
    return R.tex(f"o_glyph_{kind}_w", lambda: tg.white(tg.glyph(SMALL, kind)[0]))


def w_flames():
    return R.tex("o_flames_w", lambda: tg.white(tg.sheet(tg.flame_frames(CELL // 2, 16, 7), 4, 4)))


def weapon_frames(p, count=6):
    return [R.tex(f"o_weaponflow_{p}_{i}", (lambda i=i: tg.colorize(tg.weapon_flow(SMALL, i, count, 111), p, 1.0, 1.3)))
            for i in range(count)]


def m_mesh(geometry, tex):
    return R.mesh(f"o_{geometry}_{tex[2:]}", geometry, tex)


def ramp(palette, alpha=(0.0, 1.0, 1.0, 0.6, 0.0), hot=(1.0, 0.95, 0.8, 0.55, 0.3)):
    stops = tg.PALETTES[palette]
    ts = [s[0] for s in stops]
    out = []
    for a, h in zip(alpha, hot):
        rgb = [float(round(np.interp(h, ts, [s[1][c] for s in stops]), 3)) for c in range(3)]
        out.append(rgb + [a])
    return out


def _vec(v):
    return [round(float(c), 4) for c in v]


def _matrix(angle):
    c, s = math.cos(angle), math.sin(angle)
    return [round(c, 4), round(-s, 4), 0.0, 0.0, round(s, 4), round(c, 4), 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 1.0]


ADD_FLAGS = 0x104
DEPTHLESS_FLAGS = 0x104 | 0x400


def board(tex, size, *, life, fade_in=0.0, fade_out=0.0, start=0.0, pos=(0, 0, 0), vel=(0, 0, 0), accel=(0, 0, 0),
          grow=(0, 0), grow_accel=(0, 0), spin=0.0, add=True, atlas=None, frames=None, fps=0.0, wrap=False, num=1,
          angle=0.0, ground=False, gap=0.08, textures=None, overlay=False):
    w, h = (size, size) if isinstance(size, (int, float)) else size
    part = {
        "type": "BillBoard",
        "blend": "add" if add else "alpha",
        "srcBlend": 5,
        "destBlend": 2 if add else 6,
        "renderFlags": DEPTHLESS_FLAGS if overlay else ADD_FLAGS,
        "tex": textures if textures is not None else [tex],
        "frameCount": len(textures) if textures is not None else 1,
        "texFPS": fps,
        "life": life,
        "fadeIn": fade_in,
        "fadeOut": fade_out,
        "startTime": start,
        "initPos": _vec(pos),
        "initVel": _vec(vel),
        "accel": _vec(accel),
        "rotVel": _vec((0.0, spin, 0.0) if ground else (spin, 0.0, 0.0)),
        "sizeW": w,
        "sizeH": h,
        "num": num,
        "sizeVel": _vec(grow),
        "sizeAccel": _vec(grow_accel),
        "frameWrap": wrap,
    }
    if atlas:
        part["atlas"] = [atlas[0], atlas[1]]
        part["atlasFrames"] = atlas[2] if len(atlas) > 2 else atlas[0] * atlas[1]
    if angle and not ground:
        part["matrix"] = _matrix(angle)
    if ground:
        part["flat"] = True
        part["gap"] = gap
    return part


def ground(tex, size, **kw):
    return board(tex, size, ground=True, **kw)


def particles(tex, *, count, plife=(0.4, 0.8), size=(0.1, 0.2), speed=2.0, spread=180.0, direction=(0, 1, 0),
              gravity=(0, 0, 0), box=(0, 0, 0), centre=(0, 0, 0), colors=None, add=True, burst=True, window=0.0,
              start=0.0, size_vel=(0, 0), roll=0.0, gather=False, gather_point=(0, 0, 0), atlas=None, fps=0.0,
              flat=False, pos=(0, 0, 0), vel=(0, 0, 0)):
    cycle = plife[1]
    part = {
        "type": "Particles",
        "blend": "add" if add else "alpha",
        "srcBlend": 5,
        "destBlend": 2 if add else 6,
        "renderFlags": ADD_FLAGS,
        "tex": [tex],
        "frameCount": 1,
        "texFPS": fps,
        "startTime": start,
        "fadeIn": 0.0,
        "fadeOut": 0.0,
        "numParticles": count,
        "sizeMin": size[0],
        "sizeMax": size[1],
        "lifeMin": plife[0],
        "lifeMax": plife[1],
        "spread": spread,
        "speed": speed,
        "emitDir": _vec(direction),
        "gravity": _vec(gravity),
        "emitBoxCentre": _vec(centre),
        "emitBoxExtent": _vec(box),
        "sizeVel": _vec(size_vel),
        "rollRate": roll,
        "initPos": _vec(pos),
        "initVel": _vec(vel),
    }
    if burst:
        part["life"] = round(max(0.02, cycle * 0.16), 3)
        part["emitInterval"] = cycle
        part["numCreate"] = count
    else:
        part["life"] = window
        part["emitInterval"] = round(cycle / count, 4)
        part["numCreate"] = 1
    if colors:
        part["colorLUT"] = colors
    if gather:
        part["emitType"] = 2
        part["gatherPoint"] = _vec(gather_point)
    if atlas:
        part["atlas"] = [atlas[0], atlas[1]]
        part["atlasFrames"] = atlas[2] if len(atlas) > 2 else atlas[0] * atlas[1]
    if flat:
        part["rotAbs"] = True
        part["rot"] = [90.0, 0.0, 0.0]
    return part


def mesh(ref, *, life, fade_in=0.0, fade_out=0.0, start=0.0, pos=(0, 0, 0), vel=(0, 0, 0), scale=(1, 1, 1),
         scale_vel=(0, 0, 0), scale_accel=(0, 0, 0), spin=(0, 0, 0), uv_move=(0, 0), add=True):
    part = {
        "type": "Mesh",
        "blend": "add" if add else "alpha",
        "srcBlend": 5,
        "destBlend": 2 if add else 6,
        "renderFlags": ADD_FLAGS,
        "tex": [],
        "life": life,
        "fadeIn": fade_in,
        "fadeOut": fade_out,
        "startTime": start,
        "initPos": _vec(pos),
        "initVel": _vec(vel),
        "meshRef": ref,
        "unitScale": _vec(scale),
        "scaleVel": _vec(scale_vel),
        "scaleAccel": _vec(scale_accel),
        "rotVel": _vec(spin),
    }
    if uv_move != (0, 0):
        part["textureMoveDirection"] = 1
        part["textureMove"] = _vec(uv_move)
    return part


def effect(name, parts, *, life=0.0, velocity=0.0, centre_y=0.0, scale_mode=0):
    return R.effect(name, {
        "name": name,
        "version": 3,
        "scaleMode": scale_mode,
        "life": life,
        "velocity": velocity,
        "centreY": centre_y,
        "parts": [p for p in parts if p],
    })
