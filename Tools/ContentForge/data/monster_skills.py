"""Monster skill set: tiered archetypes written for this project, cast by NPCs through Magic1/Magic3."""

import json
from pathlib import Path

HERE = Path(__file__).resolve().parent
OUTPUT = HERE / "monster_skills.json"

FIRST_ID = 800000
LAST_ID = 800999

TIERS = [
    {"tier": 1, "minLevel": 1, "maxLevel": 9},
    {"tier": 2, "minLevel": 10, "maxLevel": 24},
    {"tier": 3, "minLevel": 25, "maxLevel": 39},
    {"tier": 4, "minLevel": 40, "maxLevel": 54},
    {"tier": 5, "minLevel": 55, "maxLevel": 64},
    {"tier": 6, "minLevel": 65, "maxLevel": 80},
]

ROMAN = ["", "I", "II", "III", "IV", "V", "VI"]

# Flat magic damage and flat NPC heal per tier (MagicType3.FirstDamage).
BOLT_DAMAGE = [0, 45, 120, 260, 480, 800, 1250]
MEND_AMOUNT = [0, 160, 420, 950, 1800, 3200, 5200]
# Flat bonus added to the monster's own attack before armour (MagicType1/2.AddDamage).
STRIKE_BONUS = [0, 8, 24, 55, 100, 160, 240]

ARCHETYPES = [
    {"slot": 1, "key": "strike", "name": "Savage Swipe", "use": "Magic1", "type": 1, "element": "None",
     "cast": 5, "cooldown": 40, "range": 0, "hit": 20, "bonus": 1.0,
     "text": "A fast raking blow: the monster's attack plus {pct}% and {add} extra damage."},
    {"slot": 2, "key": "heavy", "name": "Bone Crusher", "use": "Magic1", "type": 1, "element": "None",
     "cast": 10, "cooldown": 80, "range": 0, "hit": 60, "bonus": 1.5,
     "text": "A slow, crushing blow: the monster's attack plus {pct}% and {add} extra damage."},
    {"slot": 3, "key": "thrown", "name": "Hurled Rock", "use": "Magic1", "type": 2, "element": "None",
     "cast": 8, "cooldown": 60, "range": 20, "bonus": 1.0,
     "text": "Throws a rock at a distant foe: the monster's attack plus {add} damage."},
    {"slot": 4, "key": "shot", "name": "Barbed Shot", "use": "Magic1", "type": 2, "element": "None",
     "cast": 6, "cooldown": 50, "range": 26, "bonus": 1.2,
     "text": "Looses a barbed missile from range: the monster's attack plus {add} damage."},
    {"slot": 10, "key": "fire_bolt", "name": "Cinder Bolt", "use": "Magic1", "type": 3, "element": "Fire",
     "cast": 15, "cooldown": 60, "range": 18, "scale": 1.0,
     "text": "Hurls a clot of burning cinders for {dmg} fire damage."},
    {"slot": 11, "key": "cold_bolt", "name": "Rime Shard", "use": "Magic1", "type": 3, "element": "Cold",
     "cast": 15, "cooldown": 60, "range": 18, "scale": 0.95,
     "text": "Flings a splinter of ice for {dmg} cold damage."},
    {"slot": 12, "key": "lightning_bolt", "name": "Storm Lash", "use": "Magic1", "type": 3, "element": "Lightning",
     "cast": 12, "cooldown": 60, "range": 18, "scale": 1.05,
     "text": "Cracks a whip of lightning for {dmg} lightning damage."},
    {"slot": 13, "key": "poison_bolt", "name": "Venom Spit", "use": "Magic1", "type": 3, "element": "Poison",
     "cast": 10, "cooldown": 60, "range": 14, "scale": 0.9,
     "text": "Spits burning venom for {dmg} poison damage."},
    {"slot": 14, "key": "magic_bolt", "name": "Void Pulse", "use": "Magic1", "type": 3, "element": "Magic",
     "cast": 15, "cooldown": 60, "range": 18, "scale": 1.0,
     "text": "Releases a pulse of raw force for {dmg} magic damage."},
    {"slot": 20, "key": "slow", "name": "Mire Grasp", "use": "Magic1", "type": 4, "element": "None",
     "cast": 10, "cooldown": 150, "range": 15, "curse": "Slow", "amount": 40, "duration": 6,
     "text": "Clinging mud slows the target by {amount}% for {duration} seconds."},
    {"slot": 21, "key": "weaken", "name": "Sapping Howl", "use": "Magic1", "type": 4, "element": "None",
     "cast": 10, "cooldown": 150, "range": 15, "curse": "Weaken", "amount": 20, "duration": 8,
     "text": "A draining howl lowers the target's attack by {amount}% for {duration} seconds."},
    {"slot": 22, "key": "armor_break", "name": "Rusting Touch", "use": "Magic1", "type": 4, "element": "None",
     "cast": 10, "cooldown": 150, "range": 10, "curse": "ArmorBreak", "amount": 25, "duration": 8,
     "text": "Corrodes the target's armour, lowering defence by {amount}% for {duration} seconds."},
    {"slot": 23, "key": "stun", "name": "Stunning Roar", "use": "Magic1", "type": 4, "element": "None",
     "cast": 12, "cooldown": 200, "range": 10, "curse": "Stun", "amount": 0, "duration": 2,
     "text": "A deafening roar stuns the target for {duration} seconds."},
    {"slot": 24, "key": "silence", "name": "Choking Spores", "use": "Magic1", "type": 4, "element": "None",
     "cast": 10, "cooldown": 200, "range": 12, "curse": "Silence", "amount": 0, "duration": 4,
     "text": "A cloud of spores stops the target casting for {duration} seconds."},
    {"slot": 25, "key": "root", "name": "Binding Roots", "use": "Magic1", "type": 4, "element": "None",
     "cast": 12, "cooldown": 200, "range": 15, "curse": "Root", "amount": 0, "duration": 3,
     "text": "Roots burst from the ground and hold the target in place for {duration} seconds."},
    {"slot": 30, "key": "mend", "name": "Kindred Mending", "use": "Magic3", "type": 3, "element": "None",
     "cast": 20, "cooldown": 100, "range": 15, "heal": True,
     "text": "Restores {dmg} health to the monster or a nearby ally."},
    {"slot": 40, "key": "boss_slam", "name": "Earthsplitter", "use": "Magic1", "type": 1, "element": "None",
     "cast": 20, "cooldown": 120, "range": 0, "hit": 120, "bonus": 3.0, "boss": True,
     "text": "A boss slams the ground: its attack plus {pct}% and {add} extra damage."},
    {"slot": 41, "key": "boss_fire", "name": "Firestorm", "use": "Magic1", "type": 3, "element": "Fire",
     "cast": 25, "cooldown": 150, "range": 20, "scale": 2.2, "radius": 8, "boss": True,
     "text": "A boss calls down burning rain for {dmg} fire damage."},
    {"slot": 42, "key": "boss_cold", "name": "Glacial Tempest", "use": "Magic1", "type": 3, "element": "Cold",
     "cast": 25, "cooldown": 150, "range": 20, "scale": 2.1, "radius": 8, "boss": True,
     "text": "A boss whips up a freezing gale for {dmg} cold damage."},
    {"slot": 43, "key": "boss_lightning", "name": "Thunderhead", "use": "Magic1", "type": 3, "element": "Lightning",
     "cast": 25, "cooldown": 150, "range": 20, "scale": 2.3, "radius": 8, "boss": True,
     "text": "A boss summons a crackling storm cloud for {dmg} lightning damage."},
    {"slot": 44, "key": "boss_terror", "name": "Dread Presence", "use": "Magic1", "type": 4, "element": "None",
     "cast": 15, "cooldown": 300, "range": 12, "curse": "Stun", "amount": 0, "duration": 4, "boss": True,
     "text": "A boss unleashes pure terror, stunning the target for {duration} seconds."},
    {"slot": 45, "key": "boss_maw", "name": "Devouring Maw", "use": "Magic1", "type": 1, "element": "None",
     "cast": 18, "cooldown": 180, "range": 0, "hit": 200, "bonus": 4.0, "boss": True,
     "text": "A boss bites down with its full weight: its attack plus {pct}% and {add} extra damage."},
    {"slot": 46, "key": "boss_plague", "name": "Plague Cloud", "use": "Magic1", "type": 3, "element": "Poison",
     "cast": 25, "cooldown": 150, "range": 18, "scale": 2.0, "radius": 8, "boss": True,
     "text": "A boss breathes a choking plague for {dmg} poison damage."},
]


def skill_id(tier, slot):
    return FIRST_ID + tier * 100 + slot


def build_skill(archetype, tier):
    add = round(STRIKE_BONUS[tier] * archetype.get("bonus", 0))
    pct = archetype.get("hit", 0) + (tier - 1) * 5 if archetype["type"] == 1 else 0
    if archetype.get("heal"):
        dmg = MEND_AMOUNT[tier]
    elif archetype["type"] == 3:
        dmg = round(BOLT_DAMAGE[tier] * archetype.get("scale", 1.0))
    else:
        dmg = 0
    duration = archetype.get("duration", 0)
    if archetype["type"] == 4 and archetype["curse"] not in ("Stun", "Root"):
        duration += tier
    amount = archetype.get("amount", 0)
    entry = {
        "id": skill_id(tier, archetype["slot"]),
        "name": f"{archetype['name']} {ROMAN[tier]}",
        "description": archetype["text"].format(pct=pct, add=add, dmg=dmg, amount=amount, duration=duration),
        "tier": tier,
        "slot": archetype["slot"],
        "archetype": archetype["key"],
        "use": archetype["use"],
        "boss": archetype.get("boss", False),
        "magicType": archetype["type"],
        "element": archetype["element"],
        "castTenths": archetype["cast"],
        "cooldownTenths": archetype["cooldown"],
        "range": archetype["range"],
    }
    if archetype["type"] == 1:
        entry["hit"] = pct
        entry["addDamage"] = add
    elif archetype["type"] == 2:
        entry["addDamage"] = add
    elif archetype["type"] == 3:
        entry["amount"] = dmg
        entry["radius"] = archetype.get("radius", 0)
    else:
        entry["curse"] = archetype["curse"]
        entry["curseAmount"] = amount
        entry["duration"] = duration
    return entry


def build():
    skills = [build_skill(archetype, tier["tier"]) for archetype in ARCHETYPES for tier in TIERS]
    skills.sort(key=lambda skill: skill["id"])
    ids = [skill["id"] for skill in skills]
    assert len(ids) == len(set(ids)) and all(FIRST_ID <= i <= LAST_ID for i in ids)
    return {
        "idRange": {"first": FIRST_ID, "last": LAST_ID},
        "idFormula": "id = 800000 + tier * 100 + slot",
        "usage": {
            "Magic1": "NPC attack skill (NpcData.Magic1); needs NpcData.MagicAttack > 0 to be cast.",
            "Magic3": "NPC heal skill (NpcData.Magic3); cast by healer NPCs on themselves or allies.",
        },
        "tiers": TIERS,
        "archetypes": [
            {"slot": a["slot"], "key": a["key"], "name": a["name"], "use": a["use"], "boss": a.get("boss", False),
             "magicType": a["type"], "element": a["element"]}
            for a in ARCHETYPES
        ],
        "skills": skills,
    }


def load():
    return build()["skills"]


def main():
    OUTPUT.write_text(json.dumps(build(), indent=1, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
    print(f"wrote {OUTPUT}")


if __name__ == "__main__":
    main()
