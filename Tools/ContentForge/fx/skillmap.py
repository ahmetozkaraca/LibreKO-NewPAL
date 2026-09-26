"""Maps every catalog skill to original self, flying and target effects, built from its catalog fields."""

import json

import effects as fx
from forge import board, ground, particles, effect, ramp, t_ring, t_shock, t_flare, w_mote

ROOT_PART = -1
TERRAIN_PART = 255

CURSES = {
    "Slow": ("frost", "frost", "down"),
    "Root": ("frost", "shackle", None),
    "ArmorBreak": ("earth", "war", "crack"),
    "Weaken": ("ember", "war", "down"),
    "Stun": ("storm", "arcane", "star"),
    "Cripple": ("blood", "curse", "crack"),
    "Silence": ("arcane", "arcane", "hush"),
    "Poison": ("venom", "curse", "drop"),
    "Mark": ("blood", "reticle", None),
    "Blind": ("white", "holy", "eye"),
    "Frailty": ("curse", "curse", "crack"),
    "Sunder": ("curse", "war", "down"),
    "Hex": ("curse", "curse", "eye"),
}


def tier_of(skill):
    return max(0.0, min(1.0, (skill.get("Requirement", 1) - 1) / 79.0))


def title_of(skill):
    return skill.get("Title") or skill.get("Name") or str(skill["Id"])


def plus_of(skill):
    return title_of(skill).endswith("+")


def bucket(tier):
    return 0.0 if tier < 0.34 else 0.5 if tier < 0.67 else 1.0


def tag(tier, plus):
    return fx.tier_tag(tier, plus)


def cast(palette, sigil, tier):
    b = bucket(tier)
    return fx.cast_charge(f"o_cast_{palette}_{sigil}_{int(b * 2)}", palette, sigil, b)


def party_wave(palette):
    return effect(f"o_wave_{palette}", [
        board(t_flare(palette), 3.0, life=0.1, fade_out=0.4, pos=(0, 1.2, 0), spin=1.5),
        ground(t_ring(palette), 1.0, life=0.25, fade_out=0.7, grow=(26, 26)),
        ground(t_shock(palette), 1.0, life=0.15, fade_out=0.5, grow=(14, 14)),
        particles(w_mote(), count=30, plife=(0.8, 1.2), size=(0.08, 0.16), speed=4.0, direction=(0, 0.2, 1),
                  spread=180, centre=(0, 0.5, 0), colors=ramp(palette)),
    ], life=1.4)


def curse_names(kind, tier, plus, strike=None, prefix="o_curse"):
    palette, sigil, glyph = CURSES[kind]
    extra = None
    if kind == "Root":
        extra = [ground(fx.t_sigil("chains", "steel"), 2.0, life=0.8, fade_in=0.1, fade_out=0.5, start=0.2, spin=0.5)]
    if strike:
        style, strike_palette = strike
        return fx.curse_strike(f"o_hexstrike_{kind.lower()}_{style}_{strike_palette}_{tag(tier, plus)}", palette, sigil,
                               glyph, tier, strike_palette, style, extra)
    return fx.curse(f"{prefix}_{kind.lower()}_{tag(tier, plus)}", palette, sigil, tier, glyph, extra)


def buff_names(skill, palette, sigil, glyph, dome=None):
    tier, plus = tier_of(skill), plus_of(skill)
    party = bool(skill.get("Buff", {}).get("Party")) or bool(skill.get("Heal", {}).get("Shape") == "Party")
    name = f"o_buff_{palette}_{sigil}_{glyph or 'none'}_{tag(tier, plus)}{'_party' if party else ''}{'_dome' if dome else ''}"
    return fx.buff(name, palette, sigil, tier, plus, glyph, party, dome), party


def entry(target=None, self1=None, self2=None, flying=None, target_part=ROOT_PART):
    return {"selfFx1": self1, "selfPart1": ROOT_PART, "selfFx2": self2, "selfPart2": ROOT_PART,
            "flyingFx": flying, "targetFx": target, "targetPart": target_part}


def warrior(s):
    tier, plus, title = tier_of(s), plus_of(s), title_of(s)
    buff = s.get("Buff", {})
    if s.get("Chain") == "WarriorBlade":
        palette = "steel" if tier < 0.45 else "ember" if tier < 0.8 else "fire"
        style = "slash" if title.startswith("Slash") else "cross" if title.startswith(("Shear", "Hell")) else "claw"
        return entry(fx.strike(f"o_war_blade_{style}_{palette}_{tag(tier, plus)}", palette, tier, plus, style))
    if "Curse" in s or s.get("Style") == "WarriorAttack":
        kind = s.get("Curse", {}).get("Kind", "Root")
        self2 = fx.dash("o_dash_steel", "steel") if s.get("Dash") else None
        return entry(curse_names(kind, tier, plus, ("slash", "steel")), self2=self2)
    if buff.get("BuffType") == 2 and buff.get("AcPct", 0) >= 200:
        return entry(fx.shield_dome("o_dome_steel_full", "steel", 1.0, False, full=True, life=2.0),
                     self2=party_wave("steel"))
    if "Resist" in buff:
        name, _ = buff_names(s, "azure", "holy", "shield")
        return entry(name, self1=None)
    if "AcPct" in buff and s.get("Style") == "WarriorDefence":
        name, _ = buff_names(s, "steel", "war", "shield", dome="steel" if title.startswith("Bulwark") else None)
        return entry(name)
    if buff.get("Party"):
        name, _ = buff_names(s, "ember", "war", "up")
        return entry(name, self1=cast("ember", "war", tier), self2=party_wave("ember"))
    if "AttackSpeed" in buff:
        name, _ = buff_names(s, "blood", "war", "up")
        return entry(name)
    name, _ = buff_names(s, "ember", "war", "up")
    return entry(name)


BOW_CURSE_PALETTE = {"Slow": "frost", "Poison": "venom", "Stun": "storm", "Mark": "blood", "Silence": "arcane",
                     "Root": "earth", "Blind": "holy"}


def rogue(s):
    tier, plus, title = tier_of(s), plus_of(s), title_of(s)
    buff = s.get("Buff", {})
    chain = s.get("Chain")
    if chain in ("RogueQuick", "RogueHeavy", "RogueFinisher"):
        palette, style, boost = {"RogueQuick": ("wind", "thrust", 0.0), "RogueHeavy": ("steel", "cross", 0.1),
                                 "RogueFinisher": ("blood", "claw", 0.25)}[chain]
        t = min(1.0, tier + boost)
        return entry(fx.strike(f"o_rogue_{style}_{palette}_{tag(t, plus)}", palette, t, plus, style))
    if s.get("Stance") == "Bow":
        kind = s.get("Curse", {}).get("Kind", "Slow")
        palette = BOW_CURSE_PALETTE[kind]
        arrow = fx.projectile(f"o_arrow_{palette}_{tag(tier, plus)}", palette, tier, plus, kind="arrow", velocity=32.0)
        return entry(curse_names(kind, tier, plus, ("thrust", palette)), self1=cast(palette, "reticle", tier),
                     flying=arrow)
    if s.get("Dash") or s.get("Leap"):
        return entry(None, self2=fx.dash("o_dash_shadow" if s.get("Dash") else "o_dash_wind",
                                         "arcane" if s.get("Dash") else "wind",
                                         "shadow" if s.get("Dash") else "ash"))
    if "Stealth" in s:
        big = bool(s["Stealth"].get("Vanish") or s["Stealth"].get("Party"))
        return entry(fx.stealth("o_stealth_big" if big else "o_stealth", big), self1=cast("arcane", "arcane", tier))
    if "Lifesteal" in buff:
        return entry(fx.drain(f"o_drain_{tag(tier, plus)}", tier, plus))
    if buff.get("Parry"):
        name, _ = buff_names(s, "steel", "war", "shield")
        return entry(name)
    if "Evasion" in buff:
        name, _ = buff_names(s, "wind", "arcane", None)
        return entry(name)
    if "Speed" in buff:
        name, party = buff_names(s, "wind", "arcane", "up")
        return entry(name, self2=party_wave("wind") if party else None)
    if "Dex" in buff:
        name, _ = buff_names(s, "wind", "reticle", "up")
        return entry(name)
    if "AttackSpeed" in buff:
        name, party = buff_names(s, "wind", "war", "up")
        return entry(name, self2=party_wave("wind") if party else None)
    if buff.get("Exposes"):
        name, _ = buff_names(s, "blood", "curse", "eye")
        return entry(name)
    name, _ = buff_names(s, "holy", "reticle", "eye")
    return entry(name, self1=cast("holy", "reticle", tier))


def mage(s):
    tier, plus, title = tier_of(s), plus_of(s), title_of(s)
    buff = s.get("Buff", {})
    chain = s.get("Chain")
    spell = s.get("Spell", {})
    field = s.get("Field")
    if chain == "MageBurn":
        return entry(fx.explosion(f"o_burn_{tag(tier, plus)}", "fire", tier * 0.6, plus, scale=0.75),
                     self1=cast("fire", "fire", tier))
    if chain == "MageShock":
        return entry(fx.lightning(f"o_shock_{tag(tier, plus)}", tier, plus), self1=cast("storm", "arcane", tier))
    if chain == "MageBlast":
        return entry(fx.explosion(f"o_blast_{tag(tier, plus)}", "fire", min(1.0, tier + 0.2), plus, scale=1.1),
                     self1=cast("fire", "fire", tier))
    if chain == "MageBolt":
        bolt = fx.projectile(f"o_bolt_fire_{tag(tier, plus)}", "fire", tier * 0.5, plus, velocity=22.0)
        return entry(fx.explosion(f"o_bolthit_{tag(tier, plus)}", "fire", tier * 0.4, plus, scale=0.55), flying=bolt)
    if chain == "MageSpear":
        kind = "orb" if title.startswith("Fire Ball") else "spear"
        flight = fx.projectile(f"o_{kind}_fire_{tag(tier, plus)}", "fire", tier, plus, kind=kind, velocity=24.0)
        return entry(fx.explosion(f"o_spearhit_{tag(tier, plus)}", "fire", tier, plus), self1=cast("fire", "fire", tier),
                     flying=flight)
    if field:
        radius = field.get("Radius", 8)
        element = field.get("Element")
        kind = field.get("Curse", {}).get("Kind")
        if field.get("AroundCaster"):
            return entry(curse_names("Root", tier, plus), self2=fx.frost_ring(f"o_frostring_{radius}", radius))
        if element == "Fire":
            lob = fx.projectile("o_lob_fire", "fire", 0.3, False, velocity=20.0)
            target = (fx.meteor(f"o_meteor_{radius}", radius, tier) if field.get("Delay")
                      else fx.fire_field(f"o_firefield_{radius}", radius, tier))
            return entry(target, self1=cast("fire", "fire", tier), flying=lob, target_part=TERRAIN_PART)
        if kind == "Blind":
            return entry(fx.fog_field(f"o_fogfield_{radius}", radius), self1=cast("arcane", "arcane", tier),
                         flying=fx.projectile("o_lob_arcane", "arcane", 0.3, False, velocity=20.0),
                         target_part=TERRAIN_PART)
        return entry(fx.frost_field(f"o_frostfield_{radius}", radius, tier, blizzard=radius >= 12),
                     self1=cast("frost", "frost", tier), flying=fx.projectile("o_lob_frost", "frost", 0.3, False, velocity=20.0),
                     target_part=TERRAIN_PART)
    if "Curse" in s:
        return entry(curse_names(s["Curse"]["Kind"], tier, plus), self1=cast("arcane", "arcane", tier))
    if s.get("Leap"):
        return entry(None, self2=fx.blink("o_blink"), flying=fx.projectile("o_lob_arcane", "arcane", 0.3, False, velocity=20.0))
    t = buff.get("BuffType")
    if t == 209:
        return entry(fx.ice_block("o_iceblock"))
    if t == 31:
        return entry(fx.shield_dome("o_dome_azure", "azure", tier, plus), self1=cast("azure", "arcane", tier))
    if "AcPct" in buff:
        name, _ = buff_names(s, "frost", "frost", "shield")
        return entry(name, self1=cast("frost", "frost", tier))
    if buff.get("Party"):
        name, _ = buff_names(s, "prism", "arcane", "up")
        return entry(name, self1=cast("arcane", "arcane", tier), self2=party_wave("arcane"))
    if t == 23:
        name, _ = buff_names(s, "arcane", "arcane", "star")
        return entry(name)
    name, _ = buff_names(s, "arcane", "arcane", "up")
    return entry(name, self1=cast("arcane", "arcane", tier))


def priest(s):
    tier, plus, title = tier_of(s), plus_of(s), title_of(s)
    buff = s.get("Buff", {})
    heal = s.get("Heal", {})
    chain = s.get("Chain")
    if chain == "PriestSmite":
        return entry(fx.holy_strike(f"o_smite_{tag(tier, plus)}", tier, plus))
    if chain == "PriestRenew":
        style = "greater" if tier >= 0.6 else "renew"
        return entry(fx.heal(f"o_heal_{style}_{tag(tier, plus)}", tier, plus, style), self1=cast("heal", "heal", tier))
    if chain == "PriestSanctuary":
        radius = heal.get("Radius", 5)
        return entry(fx.sanctuary(f"o_sanctuary_{radius}_{tag(tier, plus)}", radius, tier, plus),
                     self1=cast("holy", "holy", tier), target_part=TERRAIN_PART)
    if chain == "PriestPrayer":
        return entry(fx.heal(f"o_heal_party_{tag(tier, plus)}", tier, plus, "party"), self1=cast("heal", "heal", tier),
                     self2=party_wave("heal"))
    if chain == "PriestRevive":
        return entry(fx.heal(f"o_heal_revive_{tag(tier, plus)}", tier, plus, "revive", palette="holy"),
                     self1=cast("holy", "holy", tier))
    if "Curse" in s:
        return entry(curse_names(s["Curse"]["Kind"], tier, plus), self1=cast("curse", "curse", tier))
    party = bool(buff.get("Party"))
    self2 = None
    if "MaxHpPct" in buff:
        name, party = buff_names(s, "heal", "heal", "heart")
    elif "AcPct" in buff:
        name, party = buff_names(s, "earth", "war", "shield")
    elif "Resist" in buff:
        name, party = buff_names(s, "azure", "holy", "shield")
    elif "Shield" in buff:
        return entry(fx.shield_dome("o_dome_holy", "holy", tier, plus), self1=cast("holy", "holy", tier))
    elif "Guard" in buff:
        return entry(fx.shield_dome("o_dome_gold", "gold", 1.0, False), self1=cast("holy", "holy", tier),
                     self2=party_wave("holy"))
    elif "Rescue" in buff:
        name, party = buff_names(s, "holy", "holy", "star")
    else:
        name, party = buff_names(s, "holy", "holy", "up")
    if party:
        self2 = party_wave("holy")
    return entry(name, self1=cast("holy", "holy", tier), self2=self2)


def common(s):
    title = s.get("Name", "")
    tier = tier_of(s)
    if s.get("Cleanse"):
        return entry(fx.cleanse("o_cleanse"), self1=cast("white", "holy", tier))
    if title == "Stroke":
        return entry(fx.strike("o_strike_basic", "steel", 0.0, False, "slash"))
    if title == "Sprint":
        name, _ = buff_names(s, "wind", "arcane", "up")
        return entry(name)
    if title == "Minor Healing":
        return entry(fx.heal("o_heal_minor", 0.0, False), self1=cast("heal", "heal", 0.0))
    return entry(fx.gate("o_gate"), self1=cast("arcane", "arcane", 0.0))


CLASS_RULES = {"All": common, "Warrior": warrior, "Rogue": rogue, "Mage": mage, "Priest": priest}


def build(catalog_path):
    with open(catalog_path, encoding="utf-8-sig") as f:
        catalog = json.load(f)
    mapping = {}
    for skill in catalog:
        mapping[str(skill["Id"])] = CLASS_RULES[skill["Class"]](skill)
    return dict(sorted(mapping.items(), key=lambda kv: int(kv[0])))
