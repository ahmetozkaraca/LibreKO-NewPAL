"""Looping map effects placed by the terrain generator through fx_placements.json."""

from forge import board, ground, particles, effect, ramp, t_glow, t_flare, t_vortex, t_sigil, t_smoke, t_mist, \
    w_glow, w_spark, w_mote, w_flames, w_bubble

CAMPFIRE = "o_amb_campfire"
WARP_STONE = "o_amb_warpstone"
PORTAL = "o_amb_portal"
WATERFALL = "o_amb_waterfall"
LAVA = "o_amb_lava"
TORCH = "o_amb_torch"

NAMES = (CAMPFIRE, WARP_STONE, PORTAL, WATERFALL, LAVA, TORCH)

SMOKE_FADE = [[1, 1, 1, 0.0], [1, 1, 1, 0.3], [1, 1, 1, 0.18], [1, 1, 1, 0.0]]
MIST_FADE = [[1, 1, 1, 0.0], [1, 1, 1, 0.45], [1, 1, 1, 0.25], [1, 1, 1, 0.0]]


def campfire():
    return effect(CAMPFIRE, [
        board(t_glow("fire"), 2.6, life=0.0, pos=(0, 0.5, 0)),
        particles(w_flames(), count=10, plife=(0.5, 0.8), size=(0.7, 1.2), speed=0.9, spread=8, box=(0.25, 0.0, 0.25),
                  centre=(0, 0.25, 0), burst=False, atlas=(4, 4), fps=20.0,
                  colors=ramp("fire", alpha=(0.0, 0.95, 0.85, 0.5, 0.0))),
        particles(w_spark(), count=8, plife=(0.8, 1.4), size=(0.03, 0.06), speed=1.8, spread=25, centre=(0, 0.6, 0),
                  gravity=(0, 0.6, 0), burst=False, colors=ramp("ember")),
        particles(t_smoke("ash"), count=6, plife=(2.2, 3.2), size=(0.8, 1.4), speed=0.7, spread=12, centre=(0, 1.4, 0),
                  add=False, burst=False, size_vel=(0.6, 0.6), colors=SMOKE_FADE),
    ])


def torch():
    return effect(TORCH, [
        board(t_glow("fire"), 1.2, life=0.0),
        particles(w_flames(), count=6, plife=(0.35, 0.55), size=(0.3, 0.5), speed=0.8, spread=6, burst=False,
                  atlas=(4, 4), fps=22.0, colors=ramp("fire", alpha=(0.0, 0.95, 0.8, 0.4, 0.0))),
        particles(w_spark(), count=3, plife=(0.6, 1.0), size=(0.02, 0.04), speed=1.2, spread=20, burst=False,
                  gravity=(0, 0.5, 0), colors=ramp("ember")),
    ])


def warp_stone():
    return effect(WARP_STONE, [
        board(t_glow("azure"), 2.4, life=0.0, pos=(0, 6.2, 0)),
        board(t_flare("azure"), 1.6, life=0.0, pos=(0, 6.2, 0), spin=0.6),
        ground(t_sigil("arcane", "azure"), 5.6, life=0.0, pos=(0, 0.75, 0), spin=0.35),
        ground(t_glow("azure"), 6.4, life=0.0, pos=(0, 0.72, 0)),
        particles(w_mote(), count=14, plife=(2.0, 3.0), size=(0.06, 0.12), speed=0.6, spread=10, box=(2.4, 0.0, 2.4),
                  centre=(0, 0.8, 0), gravity=(0, 0.4, 0), burst=False, colors=ramp("azure")),
    ])


def portal():
    return effect(PORTAL, [
        board(t_vortex("arcane"), 5.4, life=0.0, pos=(0, 4.0, 0), spin=1.4),
        board(t_vortex("azure"), 4.2, life=0.0, pos=(0, 4.0, 0), spin=-2.1),
        board(t_glow("arcane"), 7.0, life=0.0, pos=(0, 4.0, 0)),
        particles(w_mote(), count=24, plife=(1.0, 1.6), size=(0.06, 0.14), speed=1.6, gather=True, box=(2.6, 3.0, 0.4),
                  centre=(0, 4.0, 0), burst=False, colors=ramp("arcane")),
    ])


def waterfall():
    return effect(WATERFALL, [
        particles(t_mist("white"), count=16, plife=(2.0, 3.0), size=(3.0, 5.0), speed=0.8, spread=60,
                  box=(5.0, 0.2, 1.5), centre=(0, 0.8, 0), add=False, burst=False, size_vel=(0.8, 0.8),
                  colors=MIST_FADE),
        particles(w_bubble(), count=30, plife=(0.6, 1.0), size=(0.08, 0.18), speed=3.5, spread=35, box=(4.0, 0.0, 0.8),
                  centre=(0, 0.3, 0), gravity=(0, -6.0, 0), burst=False, colors=ramp("white")),
    ])


def lava():
    return effect(LAVA, [
        ground(t_glow("fire"), 6.0, life=0.0, pos=(0, 0.3, 0)),
        board(t_glow("ember"), 3.0, life=0.0, pos=(0, 1.0, 0)),
        particles(w_bubble(), count=6, plife=(0.8, 1.4), size=(0.15, 0.35), speed=0.5, spread=40, box=(1.4, 0.0, 1.2),
                  centre=(0, 0.6, 0), gravity=(0, -0.4, 0), burst=False, colors=ramp("fire")),
        particles(w_glow(), count=10, plife=(1.6, 2.6), size=(0.05, 0.1), speed=1.0, spread=20, box=(1.2, 0.0, 1.0),
                  centre=(0, 0.8, 0), gravity=(0, 0.8, 0), burst=False, colors=ramp("ember")),
        particles(t_smoke("ash"), count=3, plife=(2.5, 3.5), size=(1.0, 1.8), speed=0.6, spread=15, centre=(0, 1.6, 0),
                  add=False, burst=False, size_vel=(0.5, 0.5), colors=SMOKE_FADE),
    ])


def build():
    campfire()
    torch()
    warp_stone()
    portal()
    waterfall()
    lava()
