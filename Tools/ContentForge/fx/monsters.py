"""Effects for monster skills (by archetype and tier) and for potion and scroll skills."""

import json

import effects as fx
import named
import skillmap
from forge import (board, ground, particles, mesh, m_mesh, effect, ramp, t_glow, t_flare, t_shock, t_sigil, t_puffs, t_bolts,
                   w_mote, w_spark, w_shard, w_glyph, w_bubble)

MONSTER_FIRST = 800000
MONSTER_LAST = 800999
TIER_SPAN = 100
TIERS = 6
ITEM_FIRST = 490000
ITEM_LAST = 490999
RECALL_TYPE = 8

BOLTS = {"fire_bolt": "fire", "cold_bolt": "frost", "poison_bolt": "venom", "magic_bolt": "arcane"}
CURSE_KINDS = {"slow": "Slow", "weaken": "Weaken", "armor_break": "ArmorBreak", "stun": "Stun", "silence": "Silence",
               "root": "Root"}
BOSS_PALETTE = {"boss_slam": "earth", "boss_fire": "fire", "boss_cold": "frost", "boss_lightning": "storm",
                "boss_terror": "curse", "boss_maw": "blood", "boss_plague": "venom"}
SCROLL_BUFFS = {2: ("earth", "war", "shield"), 4: ("ember", "war", "up"), 1: ("heal", "heal", "heart")}


def tier_value(tier):
    return (tier - 1) / (TIERS - 1)


def dust(t, start=0.0):
    return particles(t_puffs("earth"), count=int(8 + 8 * t), plife=(0.7, 1.1), size=(0.7, 1.4 + t), speed=2.0 + t,
                     direction=(0, 0.3, 1), spread=180, centre=(0, 0.3, 0), add=False, atlas=(4, 4), fps=16.0,
                     start=start, colors=[[1, 1, 1, 0.0], [1, 1, 1, 0.75], [1, 1, 1, 0.4], [1, 1, 1, 0.0]])


def heavy(name, t):
    parts = fx.explosion_parts("earth", t * 0.6, False, scale=0.8)
    parts += [dust(t), board(fx.t_slash("cross", "earth"), 2.2 + t, life=0.1, fade_out=0.22, pos=(0, fx.HIT_Y, 0),
                             grow=(2.0, 2.0), angle=fx.angle_of(name))]
    return effect(name, parts)


def thrown(name, t):
    parts = fx.explosion_parts("earth", t * 0.4, False, scale=0.6)
    parts += [dust(t * 0.5),
              particles(w_shard(), count=int(8 + 8 * t), plife=(0.4, 0.7), size=(0.12, 0.25), speed=5.0, spread=70,
                        centre=(0, fx.HIT_Y, 0), gravity=(0, -12, 0), colors=ramp("earth"), roll=6.0)]
    return effect(name, parts)


def boss(key, name, t):
    palette = BOSS_PALETTE[key]
    s = 1.0 + 0.5 * t
    parts = [ground(t_sigil("curse" if palette in ("curse", "blood", "venom") else "war", palette), 5.0 * s,
                    life=0.8, fade_in=0.1, fade_out=0.6, spin=1.2, num=2)]
    if key == "boss_slam":
        parts += fx.explosion_parts("earth", 1.0, False, y=0.6, scale=1.5 * s) + [dust(1.0), dust(1.0, 0.15)]
    elif key == "boss_lightning":
        parts += [board(t_bolts("storm"), (2.2 * s, 9.0 * s), life=0.45, fade_out=0.15, start=k * 0.12,
                        pos=(0.6 * (k - 1), 4.4 * s, 0), atlas=(4, 2), fps=26.0, wrap=True, num=2) for k in range(3)]
        parts += fx.explosion_parts("storm", 1.0, False, scale=1.2 * s)
    elif key == "boss_terror":
        parts += [
            board(t_sigil("curse", "curse"), 2.6 * s, life=0.6, fade_in=0.1, fade_out=0.5, pos=(0, 3.2, 0),
                  vel=(0, -1.8, 0), spin=2.5, num=2),
            particles(t_puffs("shadow"), count=20, plife=(1.0, 1.4), size=(1.2, 2.4), speed=1.2, spread=180,
                      centre=(0, 1.0, 0), box=(0.8, 0.8, 0.8), add=False, atlas=(4, 4), fps=12.0,
                      colors=[[1, 1, 1, 0.0], [1, 1, 1, 0.85], [1, 1, 1, 0.5], [1, 1, 1, 0.0]]),
            board(t_glow("curse"), 3.0 * s, life=0.15, fade_out=0.6, start=0.4, pos=(0, 1.3, 0)),
        ] + fx.glyph_parts("eye", "curse", "shadow", y=1.8, rise=0.2, size=1.6, start=0.35)
    elif key == "boss_maw":
        parts += [
            board(fx.t_slash("claw", "blood"), 3.6 * s, life=0.12, fade_out=0.25, pos=(0, fx.HIT_Y, 0), grow=(3, 3),
                  angle=0.3, num=2),
            board(fx.t_slash("claw", "blood"), 3.6 * s, life=0.12, fade_out=0.25, start=0.12, pos=(0, fx.HIT_Y, 0),
                  grow=(3, 3), angle=2.9, num=2),
            particles(w_glyph("drop"), count=24, plife=(0.5, 0.9), size=(0.12, 0.24), speed=4.5, spread=70,
                      centre=(0, fx.HIT_Y, 0), gravity=(0, -9, 0), colors=ramp("blood")),
            ground(t_shock("blood"), 1.0, life=0.12, fade_out=0.4, grow=(12, 12)),
        ]
    elif key == "boss_plague":
        parts += fx.explosion_parts("venom", 1.0, False, scale=1.3 * s)
        parts += [particles(fx.t_mist("venom"), count=14, plife=(1.4, 2.0), size=(2.4, 4.0), speed=1.0, spread=90,
                            centre=(0, 0.8, 0), box=(1.5, 0.3, 1.5),
                            colors=[[1, 1, 1, 0], [1, 1, 1, 0.8], [1, 1, 1, 0.5], [1, 1, 1, 0]]),
                  particles(w_bubble(), count=24, plife=(1.0, 1.6), size=(0.15, 0.35), speed=1.4, spread=60,
                            box=(1.5, 0.2, 1.5), gravity=(0, 0.8, 0), colors=ramp("venom"))]
    else:
        parts += fx.explosion_parts(palette, 1.0, False, scale=1.4 * s)
        falling = w_shard() if palette == "frost" else fx.w_flames()
        parts.append(particles(falling, count=int(24 + 16 * t), plife=(0.5, 0.7), size=(0.4, 0.9), speed=10.0,
                               direction=(0.2, -1, 0), spread=8, box=(2.5, 0.5, 2.5), centre=(0, 7.0, 0),
                               colors=ramp(palette), atlas=None if palette == "frost" else (4, 4),
                               fps=0.0 if palette == "frost" else 20.0, roll=4.0))
    return effect(name, parts), skillmap.party_wave(palette)


def monster_entry(archetype, tier):
    key = archetype["key"]
    t = tier_value(tier)
    tag = f"t{tier}"
    if key == "strike":
        return skillmap.entry(fx.strike(f"o_mob_strike_{tag}", "blood", t * 0.8, False, "claw"))
    if key == "heavy":
        return skillmap.entry(heavy(f"o_mob_heavy_{tag}", t))
    if key == "thrown":
        return skillmap.entry(thrown(f"o_mob_thrown_{tag}", t))
    if key == "shot":
        return skillmap.entry(fx.strike(f"o_mob_shot_{tag}", "steel", t * 0.7, False, "thrust"))
    if key in BOLTS:
        palette = BOLTS[key]
        sigil = {"fire": "fire", "frost": "frost"}.get(palette, "arcane" if palette == "arcane" else "curse")
        hit = fx.explosion(f"o_mob_{key}_{tag}", palette, t * 0.8, False, scale=0.8)
        return skillmap.entry(hit, self1=skillmap.cast(palette, sigil, t))
    if key == "lightning_bolt":
        return skillmap.entry(fx.lightning(f"o_mob_lightning_{tag}", t * 0.8, False),
                              self1=skillmap.cast("storm", "arcane", t))
    if key in CURSE_KINDS:
        return skillmap.entry(skillmap.curse_names(CURSE_KINDS[key], t, False, prefix="o_mob_curse"), self1=skillmap.cast("curse", "curse", t))
    if key == "mend":
        return skillmap.entry(fx.heal(f"o_mob_mend_{tag}", t * 0.8, False), self1=skillmap.cast("heal", "heal", t))
    if key in BOSS_PALETTE:
        target, wave = boss(key, f"o_{key}_{tag}", t)
        return skillmap.entry(target, self1=skillmap.cast(BOSS_PALETTE[key], "curse", 1.0), self2=wave)
    raise ValueError(f"no effect recipe for monster archetype {key}")


def potion(name, palette, tier):
    s = 0.8 + 0.25 * tier
    return effect(name, [
        board(t_glow(palette), 2.4 * s, life=0.15, fade_out=0.5, pos=(0, 1.0, 0)),
        board(fx.t_beam(palette), (1.4 * s, 2.8 * s), life=0.2, fade_in=0.05, fade_out=0.5, pos=(0, 1.3, 0)),
        mesh(m_mesh("cylinder", fx.t_band(palette)), life=0.35, fade_in=0.05, fade_out=0.45, scale=(0.6, 0.5, 0.6),
             vel=(0, 1.0, 0), scale_vel=(0.1, 1.2, 0.1), uv_move=(0.5, 0.0)),
        board(t_flare(palette), 1.8 * s, life=0.06, fade_out=0.35, pos=(0, 1.0, 0), spin=1.5),
        particles(w_mote(), count=int(14 + 8 * tier), plife=(0.7, 1.1), size=(0.06, 0.13), speed=1.6, spread=20,
                  box=(0.45, 0.0, 0.45), gravity=(0, 0.8, 0), colors=ramp(palette)),
        particles(w_bubble() if palette == "azure" else w_glyph("petal"), count=int(8 + 6 * tier), plife=(0.8, 1.2),
                  size=(0.1, 0.2), speed=1.0, spread=30, box=(0.35, 0.3, 0.35), centre=(0, 0.6, 0),
                  gravity=(0, 0.6, 0), colors=ramp(palette), roll=2.0),
        ground(fx.t_ring(palette), 0.6, life=0.1, fade_out=0.45, grow=(6 * s, 6 * s)),
        ground(fx.t_sigil("heal", palette), 2.0 * s, life=0.5, fade_in=0.08, fade_out=0.5, spin=1.6),
        particles(w_spark(), count=10, plife=(0.3, 0.5), size=(0.05, 0.1), speed=2.5, centre=(0, 1.0, 0),
                  colors=ramp(palette)),
    ])


def item_entry(skill_id, skill):
    desc = skill.get("desc", "").lower()
    if skill.get("type1") == RECALL_TYPE:
        return skillmap.entry(named.warp("o_recall", "holy"), self1=skillmap.cast("holy", "arcane", 0.5))
    if skill.get("buffType") in SCROLL_BUFFS:
        palette, sigil, glyph = SCROLL_BUFFS[skill["buffType"]]
        name = f"o_scroll_{palette}_{glyph}"
        return skillmap.entry(fx.buff(name, palette, sigil, 0.5, False, glyph))
    tier = (skill_id % 10 - 1) % 5
    palette = "azure" if "mana" in desc else "heal"
    return skillmap.entry(potion(f"o_potion_{palette}_{tier}", palette, tier))


def build(archetypes_path, skills_path, catalog_ids):
    with open(archetypes_path, encoding="utf-8-sig") as f:
        archetypes = {a["slot"]: a for a in json.load(f)["archetypes"]}
    with open(skills_path, encoding="utf-8-sig") as f:
        skills = json.load(f)
    mapping = {}
    for key, skill in skills.items():
        sid = int(key)
        if key in catalog_ids:
            continue
        if MONSTER_FIRST <= sid <= MONSTER_LAST:
            offset = sid - MONSTER_FIRST
            mapping[key] = monster_entry(archetypes[offset % TIER_SPAN], offset // TIER_SPAN)
        elif ITEM_FIRST <= sid <= ITEM_LAST:
            mapping[key] = item_entry(sid, skill)
        else:
            raise ValueError(f"skill {sid} is neither in the catalog nor a monster or item skill")
    return mapping
