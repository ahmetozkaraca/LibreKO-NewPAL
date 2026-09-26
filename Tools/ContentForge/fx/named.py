"""Effects the client asks for by name or by fx id, outside the skill table."""

from forge import (board, ground, particles, mesh, effect, ramp, m_mesh,
                   t_glow, t_orb, t_flare, t_ring, t_shock, t_impact, t_beam, t_chev_up, t_vortex, t_smoke, t_mote,
                   t_flow, t_sigil, t_glyph, t_puffs, t_band,
                   w_glow, w_spark, w_mote, w_ring, w_glyph)
import effects as fx

CODE_ELEMENTS = {"fire": "fire", "ice": "frost", "lighting": "storm", "poison": "venom"}

NATIONS = {"ka": "ember", "el": "azure"}

QUEST_MARKERS = {
    "obj_mora_fx_qy1": ("exclaim", "gold", "holy"),
    "obj_mora_fx_ag1": ("question", "white", "steel"),
    "obj_mora_fx_ay1": ("question", "gold", "holy"),
}

FX_IDS = {
    13042: "o_sleep",
    13080: "o_mining_strike",
    30732: "o_fishing_wait",
    32160: "o_gm_aura",
}


def hit_spark():
    return effect("damage0_1", [
        board(t_impact("steel"), 0.9, life=0.04, fade_out=0.14, grow=(3.5, 3.5), angle=0.4),
        board(t_glow("steel"), 0.9, life=0.03, fade_out=0.15),
        particles(w_spark(), count=10, plife=(0.2, 0.38), size=(0.04, 0.09), speed=5.0, gravity=(0, -9, 0),
                  colors=ramp("steel")),
    ])


def pointer_ripple(palette, size, period, pos=(0, 0.02, 0)):
    return particles(w_ring(), count=2, plife=(period, period), size=(size * 0.2, size * 0.2), speed=0.0, spread=0,
                     burst=False, size_vel=(size / period, size / period), flat=True, pos=pos,
                     colors=ramp(palette, alpha=(0.0, 1.0, 0.8, 0.4, 0.0)))


def move_marker():
    return effect("target_pointer", [
        ground(t_sigil("reticle", "gold"), 1.1, life=0.0, fade_in=0.1, spin=1.6),
        pointer_ripple("gold", 1.6, 0.9),
        particles(w_glyph("arrowdown"), count=2, plife=(0.9, 0.9), size=(0.45, 0.45), speed=1.1, spread=0,
                  direction=(0, -1, 0), centre=(0, 1.5, 0), burst=False,
                  colors=[[1.0, 0.85, 0.35, 0.0], [1.0, 0.9, 0.5, 1.0], [1.0, 0.85, 0.35, 1.0], [1.0, 0.8, 0.3, 0.0]]),
    ])


def area_pointer():
    return effect("zone_pointer", [
        board(t_mote("gold"), 0.45, life=0.0, pos=(0, 0.35, 0), spin=2.5),
        ground(t_glow("gold"), 0.8, life=0.0),
        pointer_ripple("gold", 0.9, 0.8),
    ])


def area_marker(nation, palette):
    return effect(f"region_target_{nation}_wizard", [
        ground(t_sigil("arcane", palette), 2.2, life=0.0, fade_in=0.2, spin=0.9),
        ground(t_glow(palette), 2.4, life=0.0, fade_in=0.2),
        board(t_beam(palette), (0.5, 2.2), life=0.0, fade_in=0.2, pos=(0, 1.0, 0)),
        pointer_ripple(palette, 2.6, 1.2),
    ])


def level_up(name, palette):
    return effect(name, [
        board(t_beam("holy"), (2.6, 10.0), life=1.1, fade_in=0.15, fade_out=1.0, pos=(0, 5.0, 0), num=2),
        board(t_flare("gold"), 4.0, life=0.12, fade_out=0.6, pos=(0, 1.2, 0), spin=1.2),
        ground(t_sigil("holy", "gold"), 4.2, life=1.6, fade_in=0.2, fade_out=0.8, spin=0.8, num=2),
        ground(t_sigil("war", palette), 3.0, life=1.6, fade_in=0.2, fade_out=0.8, spin=-1.2),
        ground(t_shock("gold"), 1.0, life=0.15, fade_out=0.6, grow=(14, 14)),
        ground(t_shock(palette), 1.0, life=0.15, fade_out=0.6, start=0.35, grow=(11, 11)),
        mesh(m_mesh("cylinder", t_flow(palette)), life=1.2, fade_in=0.2, fade_out=0.8, scale=(1.1, 4.0, 1.1),
             uv_move=(0.0, -1.4), spin=(0, 1.2, 0)),
        particles(w_mote(), count=48, plife=(1.2, 1.8), size=(0.09, 0.18), speed=2.6, spread=20, box=(1.0, 0.0, 1.0),
                  gravity=(0, 1.0, 0), colors=ramp("gold"), window=0.9, burst=False),
        particles(w_spark(), count=30, plife=(0.8, 1.2), size=(0.06, 0.12), speed=4.0, spread=40, centre=(0, 0.5, 0),
                  gravity=(0, -2.0, 0), colors=ramp(palette)),
        board(t_chev_up("gold"), 1.4, life=1.0, fade_in=0.2, fade_out=0.7, start=0.2, pos=(0, 2.6, 0), vel=(0, 0.9, 0)),
    ])


def warp(name, palette):
    return effect(name, [
        board(t_flare(palette), 3.4, life=0.1, fade_out=0.5, pos=(0, 1.0, 0), spin=2.0),
        ground(t_vortex(palette), 3.2, life=1.0, fade_in=0.1, fade_out=0.6, spin=5.0),
        mesh(m_mesh("cone", t_flow(palette)), life=0.8, fade_in=0.1, fade_out=0.6, scale=(1.0, 3.0, 1.0),
             spin=(0, 4.0, 0), uv_move=(0.0, 1.6)),
        particles(w_mote(), count=40, plife=(0.6, 0.9), size=(0.07, 0.14), speed=2.2, gather=True, box=(1.6, 1.2, 1.6),
                  centre=(0, 1.2, 0), colors=ramp(palette)),
        ground(t_shock(palette), 0.8, life=0.12, fade_out=0.5, grow=(9, 9)),
    ])


def stealth_cast():
    return effect("stealth_cast", [
        particles(t_puffs("shadow"), count=14, plife=(0.8, 1.2), size=(0.9, 1.6), speed=1.2, spread=180,
                  centre=(0, 0.2, 0), box=(0.3, 0.6, 0.3), add=False, atlas=(4, 4), fps=14.0,
                  colors=[[1, 1, 1, 0.0], [1, 1, 1, 0.85], [1, 1, 1, 0.5], [1, 1, 1, 0.0]]),
        particles(w_mote(), count=16, plife=(0.6, 1.0), size=(0.06, 0.12), speed=1.6, spread=180,
                  box=(0.4, 0.6, 0.4), colors=ramp("arcane")),
    ])


def clan_rank():
    return effect("clan_rank_1", [
        board(t_glow("gold"), 0.35, life=0.0),
        particles(w_mote(), count=8, plife=(0.8, 1.2), size=(0.03, 0.07), speed=0.25, spread=180, box=(0.08, 0.08, 0.08),
                  burst=False, gravity=(0, 0.3, 0), colors=ramp("gold")),
    ])


def anvil(success):
    if success:
        return effect("item_success", [
            board(t_flare("gold"), 3.2, life=0.12, fade_out=0.6, pos=(0, 0.8, 0), spin=1.5, num=2),
            board(t_glow("gold"), 2.4, life=0.2, fade_out=0.6, pos=(0, 0.8, 0)),
            ground(t_sigil("holy", "gold"), 2.4, life=0.8, fade_in=0.1, fade_out=0.6, spin=1.2),
            ground(t_shock("gold"), 0.8, life=0.12, fade_out=0.5, grow=(7, 7)),
            particles(w_spark(), count=36, plife=(0.7, 1.1), size=(0.05, 0.12), speed=4.5, spread=45,
                      centre=(0, 0.8, 0), gravity=(0, -4.0, 0), colors=ramp("gold")),
            particles(w_mote(), count=24, plife=(1.0, 1.4), size=(0.07, 0.14), speed=1.4, spread=25,
                      box=(0.5, 0.0, 0.5), gravity=(0, 0.8, 0), colors=ramp("holy")),
            board(t_chev_up("gold"), 0.9, life=0.8, fade_in=0.15, fade_out=0.6, start=0.2, pos=(0, 1.8, 0), vel=(0, 0.6, 0)),
        ])
    return effect("item_fail", [
        particles(t_puffs("ash"), count=12, plife=(0.9, 1.3), size=(0.8, 1.4), speed=1.0, spread=70,
                  centre=(0, 0.7, 0), add=False, atlas=(4, 4), fps=14.0,
                  colors=[[1, 1, 1, 0.0], [1, 1, 1, 0.8], [1, 1, 1, 0.45], [1, 1, 1, 0.0]]),
        board(t_glyph("crack", "blood", "ash"), 1.4, life=0.3, fade_in=0.05, fade_out=0.5, pos=(0, 0.9, 0)),
        board(t_impact("blood"), 1.2, life=0.05, fade_out=0.25, pos=(0, 0.8, 0), grow=(3, 3)),
        particles(w_spark(), count=20, plife=(0.5, 0.8), size=(0.04, 0.09), speed=3.0, spread=60,
                  centre=(0, 0.8, 0), gravity=(0, -9.0, 0), colors=ramp("ash")),
    ])


def quest_marker(name, glyph, fill, rim):
    return effect(name, [
        board(t_glyph(glyph, fill, rim), 0.85, life=0.0, fade_in=0.2),
        board(t_glow(fill), 1.3, life=0.0, fade_in=0.2),
        particles(w_mote(), count=6, plife=(1.0, 1.4), size=(0.05, 0.1), speed=0.3, spread=180, box=(0.3, 0.35, 0.1),
                  burst=False, gravity=(0, 0.3, 0), colors=ramp(fill)),
    ])


def sleep():
    return effect(FX_IDS[13042], [
        particles(w_glyph("zed"), count=3, plife=(1.8, 1.8), size=(0.22, 0.34), speed=0.35, spread=15,
                  direction=(0.3, 1, 0), burst=False, size_vel=(0.12, 0.12),
                  colors=[[0.7, 0.8, 1.0, 0.0], [0.8, 0.9, 1.0, 1.0], [0.8, 0.9, 1.0, 0.8], [0.7, 0.8, 1.0, 0.0]]),
    ])


def mining_strike():
    return effect(FX_IDS[13080], [
        board(t_impact("earth"), 0.8, life=0.04, fade_out=0.15, pos=(0, 0.2, 0), grow=(2.5, 2.5)),
        particles(t_puffs("earth"), count=8, plife=(0.6, 0.9), size=(0.4, 0.8), speed=1.2, spread=60,
                  centre=(0, 0.2, 0), add=False, atlas=(4, 4), fps=18.0,
                  colors=[[1, 1, 1, 0.0], [1, 1, 1, 0.7], [1, 1, 1, 0.35], [1, 1, 1, 0.0]]),
        particles(w_spark(), count=14, plife=(0.3, 0.6), size=(0.04, 0.08), speed=4.0, spread=50, centre=(0, 0.2, 0),
                  gravity=(0, -9.0, 0), colors=ramp("gold")),
    ])


def fishing_wait():
    return effect(FX_IDS[30732], [
        board(t_glow("azure"), 0.25, life=0.0),
        particles(w_ring(), count=3, plife=(1.5, 1.5), size=(0.1, 0.1), speed=0.0, spread=0, burst=False,
                  size_vel=(0.9, 0.9), flat=True, colors=ramp("white", alpha=(0.0, 0.8, 0.5, 0.2, 0.0))),
    ])


def gm_aura():
    return effect(FX_IDS[32160], [
        ground(t_sigil("holy", "prism"), 2.4, life=0.0, fade_in=0.3, spin=0.6),
        particles(w_mote(), count=18, plife=(1.2, 1.8), size=(0.05, 0.11), speed=0.8, spread=15, box=(0.6, 0.0, 0.6),
                  burst=False, gravity=(0, 0.3, 0), colors=ramp("prism", hot=(0.2, 0.4, 0.6, 0.8, 1.0))),
    ])


def build():
    hit_spark()
    for code, element in CODE_ELEMENTS.items():
        effect(f"{code}_sword_target0_1", fx.elemental_hit(element))
        effect(f"{code}_sword0_1", fx.weapon_glow(element))
        effect(f"{code}_sword_tail0_1", fx.weapon_tail(element), scale_mode=1)
    move_marker()
    area_pointer()
    for nation, palette in NATIONS.items():
        area_marker(nation, palette)
        warp(f"warp_{nation}", palette)
    level_up("karu_levelup", NATIONS["ka"])
    level_up("elmo_levelup", NATIONS["el"])
    stealth_cast()
    clan_rank()
    anvil(True)
    anvil(False)
    for name, (glyph, fill, rim) in QUEST_MARKERS.items():
        quest_marker(name, glyph, fill, rim)
    sleep()
    mining_strike()
    fishing_wait()
    gm_aura()
    return FX_IDS
