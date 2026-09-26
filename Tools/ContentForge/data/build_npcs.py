"""Build the NPC, monster, spawn, drop, zone and reward quest seed tables from the authored roster.

Run from the repository root: python Tools/ContentForge/data/build_npcs.py

Inputs: Tools/ContentForge/zones/design.json, Tools/ContentForge/data/npcs/*.json, the curated item catalog
(Server/LibreKO.Game/Seed/Catalog/Items) and the monster skill set (Tools/ContentForge/data/monster_skills.json,
read from the content/data-items branch while that file is not merged yet). Output is deterministic.
"""

import json
import math
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
FORGE = ROOT / "Tools" / "ContentForge"
ROSTER = FORGE / "data" / "npcs"
SEED = ROOT / "Server" / "LibreKO.Game" / "Seed" / "Data"
CATALOG = ROOT / "Server" / "LibreKO.Game" / "Seed" / "Catalog" / "Items"
APPSETTINGS = ROOT / "Server" / "LibreKO.Game" / "appsettings.json"
CLIENT_NAMES = ROOT / "Client" / "assets" / "original" / "data" / "npc_names.json"
SHOPS_OUT = FORGE / "data" / "npc_shops.json"
SKILLS = FORGE / "data" / "monster_skills.json"
SKILLS_BRANCH = "content/data-items"

NATIONS = {"all": 0, "karus": 1, "elmorad": 2}
NPC_SPAWN_BASE = 100
MOVE_WANDER = 1
MOVE_NONE = 0
REGEN_NORMAL = 0
ACT_ATTACKS_FIRST = 0
ACT_RETALIATES = 1
ACT_CALLS_ALLIES = 3
TYPE_MONSTER = 0
TYPE_BOSS = 3
TYPE_HEALER = 40
ZONE_EDGE_M = 8.0
CLUSTER_SIZE = 3
CLUSTER_RANGE_M = 6
GOLDEN_ANGLE = math.pi * (3.0 - math.sqrt(5.0))
SPAWN_STRETCH = (1.0, 1.25, 1.5)
SAMPLES_PER_CLUSTER = 6
SAMPLE_ROUNDS = 6
WATER_MARGIN_M = 6.0
SAFE_MARGIN_M = 12.0
START_RANGE_M = 4
INSTANCE_SETS = [(1, (35, 55)), (2, (60, 80))]
BOSS_RESPAWN_S = {"zone_032": 3600, "zone_071": 7200}
FIELD_BOSS_RESPAWN_S = 3600
ROLE_ORDER = ["gatekeeper", "warehouse", "weapon_merchant", "armor_merchant", "potion_merchant", "blacksmith",
              "clan_registrar", "quest_board", "healer", "guard", "arena_master", "warder", "banner_keeper"]
NATION_SLOT = 13
ZONE_SLOT = 30
HOME_COLUMNS = [("ElmoZone", 2), ("KarusZone", 1), ("FreeZone", 71), ("BattleZone", 61), ("BattleZone2", 72),
                ("BattleZone3", 73), ("BattleZone4", 30), ("BattleZone5", 32), ("BattleZone6", 48)]
DISPLAY_NAMES = {21: "Moradon", 1: "Karus", 2: "Elmorad", 11: "Eslant", 12: "Eslant II", 30: "Delos",
                 32: "Desperation Abyss", 71: "Ronark Land", 72: "Ardream", 73: "Ronark Land Base",
                 48: "Battle Arena", 81: "Monster Suppression Squad 1", 82: "Monster Suppression Squad 2",
                 61: "Napies Gorge"}


def load(path):
    with open(path, encoding="utf-8-sig") as handle:
        return json.load(handle)


def write_json(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    text = json.dumps(data, indent=2, ensure_ascii=False) + "\n"
    with open(path, "w", encoding="utf-8", newline="\r\n") as handle:
        handle.write(text)


def load_skills():
    if SKILLS.exists():
        return load(SKILLS)
    shown = subprocess.run(["git", "show", f"{SKILLS_BRANCH}:Tools/ContentForge/data/monster_skills.json"],
                           cwd=ROOT, capture_output=True, text=True, encoding="utf-8")
    if shown.returncode != 0:
        sys.exit("monster_skills.json is missing and the content/data-items branch does not have it")
    return json.loads(shown.stdout)


def rnd(value):
    return int(math.floor(value + 0.5))


class Formulas:
    def __init__(self, stats):
        self.mult = stats["multipliers"]

    @staticmethod
    def hp(level):
        return 40 + 15 * level + 1.4 * level * level

    @staticmethod
    def attack(level):
        return 10 + 5 * level + 0.06 * level * level

    @staticmethod
    def experience(level):
        return 2.2 * 1.19 ** level + 4 * level

    @staticmethod
    def money(level):
        return 5 + 2 * level + 0.08 * level * level

    def monster(self, level, role):
        m = self.mult[role]
        return {
            "Hp": rnd(self.hp(level) * m["hp"]),
            "Mp": rnd(20 + 6 * level),
            "Ac": rnd((10 + 3 * level) * m["ac"]),
            "Attack1": rnd(self.attack(level) * m["attack"]),
            "HitRate": rnd(60 + 6 * level),
            "EvadeRate": rnd(30 + 3 * level),
            "Resist": level // 2,
            "Experience": rnd(self.experience(level) * m["experience"]),
            "Money": rnd(self.money(level) * m["money"]),
        }


def npc_row(npc_id, name, is_monster, npc_type, level, model, **fields):
    row = {
        "Id": npc_id, "Name": name, "NpcType": npc_type, "IsMonster": is_monster,
        "IsBoss": fields.get("IsBoss", False), "Group": fields.get("Group", 0), "Rank": 0, "Title": 0,
        "Level": level, "Hp": fields.get("Hp", 1000), "Mp": fields.get("Mp", 100), "Ac": fields.get("Ac", 50),
        "Attack1": fields.get("Attack1", 0), "Attack2": 0, "Money": fields.get("Money", 0),
        "Experience": fields.get("Experience", 0), "Loyalty": fields.get("Loyalty", 0), "ModelId": model,
        "Size": fields.get("Size", 100), "WeaponType1": 0, "WeaponType2": 0,
        "HitRate": fields.get("HitRate", 100), "EvadeRate": fields.get("EvadeRate", 50),
    }
    resist = fields.get("Resist", 0)
    for key in ("FireR", "ColdR", "LightningR", "MagicR", "PoisonR", "CurseR"):
        row[key] = resist
    row.update({
        "SellingGroup": fields.get("SellingGroup", 0), "ItemGroup": fields.get("ItemGroup", 0),
        "ActType": fields.get("ActType", ACT_RETALIATES), "AttackDelay": fields.get("AttackDelay", 0),
        "Speed": fields.get("Speed", 0), "Speed1": fields.get("Speed1", 0), "Speed2": fields.get("Speed2", 0),
        "Standtime": fields.get("Standtime", 0), "AttackRange": fields.get("AttackRange", 0),
        "SearchRange": fields.get("SearchRange", 0), "TracingRange": fields.get("TracingRange", 0),
        "Bulk": fields.get("Bulk", 0), "DirectAttack": 0, "MagicAttack": 1 if fields.get("Magic1", 0) else 0,
        "Magic1": fields.get("Magic1", 0), "Magic2": 0, "Magic3": fields.get("Magic3", 0),
        "Family": fields.get("Family", 0), "AreaRange": 0.0,
    })
    return row


def position_row(zone, npc_id, act_type, x, z, count, regen_time, direction=0, spawn_range=0, special=0, room=0):
    return {
        "Index": 0, "ZoneId": zone, "NpcId": npc_id, "ActType": act_type, "DotCnt": 0, "Path": None,
        "LeftX": rnd(x), "TopZ": rnd(z), "NumNPC": count, "RegTime": regen_time, "Direction": direction,
        "SpawnRange": spawn_range, "RegenType": REGEN_NORMAL, "DungeonFamily": 0, "SpecialType": special,
        "TrapNumber": 0, "Room": room,
    }


def facing(from_x, from_z, to_x, to_z):
    dx, dz = to_x - from_x, to_z - from_z
    if dx == 0 and dz == 0:
        return 0
    heading = math.degrees(math.atan2(dx, dz)) % 360.0
    direction = rnd(heading / 2.0) % 180
    return direction if direction != 0 else 180


class Water:
    def __init__(self, zone):
        water = zone.get("water", {})
        self.lakes = [(l["center"], l["radiusM"]) for l in water.get("lakes", []) if not l.get("frozen")]
        self.rivers = [(r["points"], r["widthM"] / 2.0) for r in water.get("rivers", [])]
        moat = water.get("moat")
        self.moats = [(moat["center"], moat["radiusM"], moat["widthM"] / 2.0)] if moat else []

    def wet(self, x, z):
        for (cx, cz), radius in self.lakes:
            if math.hypot(x - cx, z - cz) < radius + WATER_MARGIN_M:
                return True
        for (cx, cz), radius, half in self.moats:
            if abs(math.hypot(x - cx, z - cz) - radius) < half + WATER_MARGIN_M:
                return True
        for points, half in self.rivers:
            for (ax, az), (bx, bz) in zip(points, points[1:]):
                if segment_distance(x, z, ax, az, bx, bz) < half + WATER_MARGIN_M:
                    return True
        return False


def segment_distance(px, pz, ax, az, bx, bz):
    vx, vz = bx - ax, bz - az
    length = vx * vx + vz * vz
    t = 0.0 if length == 0 else max(0.0, min(1.0, ((px - ax) * vx + (pz - az) * vz) / length))
    return math.hypot(px - (ax + t * vx), pz - (az + t * vz))


class Builder:
    def __init__(self):
        self.design = load(FORGE / "zones" / "design.json")
        self.monsters = load(ROSTER / "monsters.json")
        self.town = load(ROSTER / "town.json")
        self.drops = load(ROSTER / "drops.json")
        self.quests = load(ROSTER / "quests.json")
        self.shops = load(ROSTER / "shops.json")
        self.models = load(ROSTER / "models.json")["models"]
        self.skills = load_skills()
        self.aggressive_zones = set(load(APPSETTINGS)["GameServer"]["Monsters"]["AggressiveZones"])
        self.formulas = Formulas(self.monsters["stats"])
        self.catalog = self.load_catalog()
        self.npcs = []
        self.positions = []
        self.drop_rows = []
        self.species = {}
        self.area_species = {}
        self.next_monster = self.monsters["idRange"]["first"]
        self.family_index = {name: index + 1 for index, name in enumerate(sorted(self.monsters["families"]))}
        self.skill_ids = {(s["tier"], s["archetype"]): s["id"] for s in self.skills["skills"]}
        self.skill_tiers = self.skills["tiers"]

    def load_catalog(self):
        items = {}
        for path in sorted(CATALOG.glob("*.json")):
            for item in load(path):
                items[item["Id"]] = dict(item, File=path.stem)
        return items

    def zones(self):
        return self.design["zones"]

    def zone_by_stem(self, stem):
        return next(zone for zone in self.zones() if zone["stem"] == stem)

    def skill(self, level, archetype):
        if not archetype:
            return 0
        tier = next(t["tier"] for t in self.skill_tiers if t["minLevel"] <= level <= t["maxLevel"])
        return self.skill_ids[(tier, archetype)]

    def family_style(self, family, theme):
        base = self.monsters["families"][family]
        style = dict(base)
        if theme and theme in base.get("themes", {}):
            style.update(base["themes"][theme])
        return style

    def species_for(self, zone, area, role, level, band, boss_name=None):
        family = area["family"]
        theme = self.monsters["themesByZone"].get(zone["stem"])
        if theme not in self.monsters["families"][family].get("themes", {}):
            theme = None
        style = self.family_style(family, theme)
        middle = (band[0] + band[1]) / 2.0
        bracket = next(b for b in style["brackets"] if middle <= b["upTo"])
        role_index = ["common", "veteran", "elite"].index(role) if role != "boss" else 2
        name = boss_name or bracket["names"][role_index]
        aggressive = role in ("elite", "boss") or any(z in self.aggressive_zones for z in zone["ids"])
        key = (family, theme, role, level, aggressive, name)
        if key in self.species:
            return self.species[key]
        npc_id = self.next_monster
        self.next_monster += 1
        if npc_id > self.monsters["idRange"]["last"]:
            sys.exit("monster id range exhausted")
        stats = self.formulas.monster(level, role)
        skills = style["skills"]
        heal = self.skill(level, skills.get("heal")) if style.get("healer") == role else 0
        act = ACT_ATTACKS_FIRST if aggressive else (ACT_CALLS_ALLIES if style["pack"] else ACT_RETALIATES)
        model = style["bossModel"] if role == "boss" else style["models"][role_index]
        size = style["size"] + (50 if role == "boss" else 15 if role == "elite" else 0)
        row = npc_row(
            npc_id, name, True, TYPE_BOSS if role == "boss" else (TYPE_HEALER if heal else TYPE_MONSTER), level, model,
            IsBoss=role == "boss", Hp=stats["Hp"], Mp=stats["Mp"], Ac=stats["Ac"], Attack1=stats["Attack1"],
            Money=stats["Money"], Experience=stats["Experience"], Size=size, HitRate=stats["HitRate"],
            EvadeRate=stats["EvadeRate"], Resist=stats["Resist"], ItemGroup=npc_id, ActType=act,
            AttackDelay=1500 if role != "boss" else 1800, Speed=3, Speed1=3, Speed2=6, Standtime=3000,
            AttackRange=4 if role != "boss" else 6, SearchRange=15 if role != "boss" else 20,
            TracingRange=30 if role != "boss" else 45, Bulk=100 if size < 130 else 200,
            Magic1=self.skill(level, skills.get(role)), Magic3=heal, Family=self.family_index[family])
        self.npcs.append(row)
        self.drop_rows.append(self.drop_row(npc_id, family, role, level))
        self.species[key] = npc_id
        return npc_id

    def drop_row(self, npc_id, family, role, level):
        rules = self.drops
        chance = rules["chances"][role]
        rank = next(r["rank"] for r in rules["potionRanks"] if level <= r["upTo"])
        scroll = next(s["item"] for s in rules["upgradeScrolls"] if level <= s["upTo"])
        gear = self.gear_for(level)
        pick = lambda pool, salt: pool[(npc_id * 7 + salt) % len(pool)] if pool else 0
        accessory_tier = max((a["tier"] for a in rules["accessoryTiers"] if level >= a["from"]), default=0)
        accessories = sorted(i for i, item in self.catalog.items()
                             if item["File"] == "Accessories" and item.get("Tier") == accessory_tier)
        material = rules["familyMaterials"].get(family, 0)
        slots = [(rules["hpPotions"][str(rank)], chance["hp"]), (rules["mpPotions"][str(rank)], chance["mp"]),
                 (scroll, chance["scroll"]), (pick(gear, 0), chance["gear"])]
        if accessories and chance["accessory"]:
            slots.append((pick(accessories, 3), chance["accessory"]))
        if role in ("elite", "boss"):
            slots.append((pick(gear, 5), chance["gear"]))
        if role == "boss":
            slots.append((rules["blessedScroll"], chance["blessed"]))
            slots.append((rules["goldBar"], chance["goldBar"]))
        elif material:
            slots.append((material, chance["material"]))
        slots = [slot for slot in slots if slot[0] and slot[1] > 0][:7]
        row = {"Index": npc_id, "IsMonster": True}
        for index in range(7):
            item, percent = slots[index] if index < len(slots) else (0, 0)
            row[f"Item{index + 1}"] = item
            row[f"Percent{index + 1}"] = percent
        return row

    def gear_for(self, level):
        tiers = self.drops["tierLevels"]
        tier = max(int(t) for t, need in tiers.items() if need <= level)
        return sorted(i for i, item in self.catalog.items()
                      if item["File"] in ("Weapons", "Armor", "Shields")
                      and item.get("Tier") == tier and item.get("Plus") == 0)

    def spawn_points(self, zone, center, radius, count):
        for stretch in SPAWN_STRETCH:
            points = self.try_spawn_points(zone, center, radius * stretch, count)
            if len(points) == count:
                return points
        sys.exit(f"{zone['stem']}: no room for {count} dry spawn points near {center}")

    def try_spawn_points(self, zone, center, radius, count):
        water = Water(zone)
        safe = [(s["center"], s["radiusM"]) for s in zone.get("safeAreas", [])]
        size = zone["sizeM"]
        points = []
        attempt = 0
        samples = count * SAMPLES_PER_CLUSTER
        while len(points) < count and attempt < samples * SAMPLE_ROUNDS:
            k = attempt
            attempt += 1
            reach = radius * math.sqrt((k % samples + 0.5) / samples)
            angle = k * GOLDEN_ANGLE
            x = center[0] + reach * math.cos(angle)
            z = center[1] + reach * math.sin(angle)
            if not (ZONE_EDGE_M <= x <= size - ZONE_EDGE_M and ZONE_EDGE_M <= z <= size - ZONE_EDGE_M):
                continue
            if water.wet(x, z):
                continue
            if any(math.hypot(x - sx, z - sz) < sr + SAFE_MARGIN_M for (sx, sz), sr in safe):
                continue
            if any(math.hypot(x - px, z - pz) < CLUSTER_RANGE_M * 2 for px, pz in points):
                continue
            points.append((x, z))
        return points

    def spawn_area(self, zone, zone_id, area, band, room=0):
        center, radius = area["center"], area["radiusM"]
        low, high = band
        middle = rnd((low + high) / 2.0)
        boss = area.get("boss", False)
        ids = []
        total = rnd(3 + radius * 0.22)
        if boss and radius < 60:
            total = 2
        roles = []
        if boss and radius < 60:
            roles = [("elite", high, total)]
        else:
            common = rnd(total * self.monsters["roles"]["common"]["share"])
            veteran = rnd(total * self.monsters["roles"]["veteran"]["share"])
            elite = max(1, total - common - veteran)
            roles = [("common", low, common), ("veteran", middle, veteran), ("elite", high, elite)]
        clusters = []
        for role, level, count in roles:
            npc_id = self.species_for(zone, area, role, level, band)
            ids.append(npc_id)
            while count > 0:
                clusters.append((npc_id, role, level, min(CLUSTER_SIZE, count)))
                count -= CLUSTER_SIZE
        points = self.spawn_points(zone, center, radius, len(clusters))
        for (npc_id, role, level, count), (x, z) in zip(clusters, points):
            regen = rnd(20 + 0.4 * level) if role != "elite" else rnd(120 + 3 * level)
            self.positions.append(position_row(zone_id, npc_id, MOVE_WANDER, x, z, count, regen,
                                               spawn_range=CLUSTER_RANGE_M, room=room))
        if boss:
            name = self.monsters["bosses"][f"{zone['stem']}/{area['name']}"]
            boss_id = self.species_for(zone, area, "boss", high, band, boss_name=name)
            ids.append(boss_id)
            regen = BOSS_RESPAWN_S.get(zone["stem"], FIELD_BOSS_RESPAWN_S)
            self.positions.append(position_row(zone_id, boss_id, MOVE_WANDER, center[0], center[1], 1, regen,
                                               room=room))
            self.area_species[f"{zone['stem']}/{area['name']}#boss"] = [boss_id]
        return ids

    def build_monsters(self):
        for zone in self.zones():
            for zone_id in zone["ids"]:
                for area in zone["spawnAreas"]:
                    key = f"{zone['stem']}/{area['name']}"
                    if area.get("scaling"):
                        for room, band in INSTANCE_SETS:
                            ids = self.spawn_area(zone, zone_id, area, band, room=room)
                            self.area_species.setdefault(key, [])
                            self.area_species[key] += [i for i in ids if i not in self.area_species[key]]
                    else:
                        ids = self.spawn_area(zone, zone_id, area, area["levels"])
                        self.area_species.setdefault(key, [])
                        self.area_species[key] += [i for i in ids if i not in self.area_species[key]]

    def town_center(self, zone):
        for feature in zone["features"]:
            if feature["kind"] in ("town", "castle_town"):
                return feature["center"]
        return None

    def camp_center(self, zone, nation):
        for feature in zone["features"]:
            if feature["kind"] == "camp" and feature["name"].startswith(nation):
                return feature["center"]
        for area in zone.get("safeAreas", []):
            return area["center"]
        return zone["arrivals"]["default"]

    def functional_id(self, zone_order, role, elmorad_variant):
        npc_id = 19100 + ZONE_SLOT * zone_order + (NATION_SLOT if elmorad_variant else 0) + ROLE_ORDER.index(role)
        if npc_id > self.town["idRange"]["last"]:
            sys.exit("town NPC id range exhausted")
        return npc_id

    @staticmethod
    def warp_group(zone, x, z):
        gates = [gate for gate in zone["gates"] if gate["kind"] == "warp_list"]
        if not gates:
            sys.exit(f"{zone['stem']}: a warp keeper stands in a zone without warp_list gates")
        nearest = min(range(len(gates)), key=lambda i: math.hypot(gates[i]["at"][0] - x, gates[i]["at"][1] - z))
        return nearest + 1

    def functional_row(self, npc_id, name, role, nation, shop_group, warp_group=0):
        spec = self.town["roles"][role]
        model = self.town["nationModels"].get(role, {}).get(nation, spec["model"])
        group = NATIONS[nation] if spec.get("keepsNation") else warp_group
        if role in ("guard", "warder", "banner_keeper"):
            level = self.town["guardLevel"] if role == "guard" else 75
            multiplier = {"guard": 12.0, "warder": 6.0, "banner_keeper": 10.0}[role]
            return npc_row(npc_id, name, False, spec["npcType"], level, model, Group=group,
                           Hp=rnd(self.formulas.hp(level) * multiplier), Mp=500, Ac=rnd((10 + 3 * level) * 1.5),
                           Attack1=rnd(self.formulas.attack(level) * 1.5), HitRate=rnd(60 + 6 * level) * 2,
                           EvadeRate=rnd(30 + 3 * level), Resist=level // 2, ActType=ACT_ATTACKS_FIRST,
                           AttackDelay=1500, Speed=3, Speed1=3, Speed2=6, Standtime=3000, AttackRange=4,
                           SearchRange=18, TracingRange=30, Bulk=100)
        return npc_row(npc_id, name, False, spec["npcType"], 50, model, Group=group, Hp=30000, Mp=1000, Ac=300,
                       SellingGroup=shop_group, Resist=25)

    def build_town(self):
        rows = {}
        for zone_order, zone in enumerate(self.zones()):
            names = self.town["names"].get(zone["stem"], {})
            spots = zone["npcSpots"]
            center = self.town_center(zone)
            for zone_id in zone["ids"]:
                for spot, (x, z) in spots.items():
                    nation, role = self.split_spot(spot, names)
                    if len(zone["ids"]) > 1 and nation != self.zone_nation(zone, zone_id):
                        continue
                    base = role if not role.startswith("guard_") else "guard"
                    elmorad_variant = nation == "elmorad" and names.get("nation") is None
                    npc_id = self.functional_id(zone_order, base, elmorad_variant)
                    name = names.get(f"{nation}_{base}") or names.get(base)
                    if name is None:
                        sys.exit(f"{zone['stem']}: no name for {spot}")
                    shop_key = self.town["roles"][base].get("shop")
                    shop_group = self.shops["groups"][names["shops"][shop_key]]["id"] if shop_key else 0
                    group = self.warp_group(zone, x, z) if self.town["roles"][base].get("warpKeeper") else 0
                    rows.setdefault(npc_id, self.functional_row(npc_id, name, base, nation, shop_group, group))
                    anchor = center or self.camp_center(zone, nation)
                    if base == "guard":
                        direction = facing(anchor[0], anchor[1], x, z)
                    else:
                        direction = facing(x, z, anchor[0], anchor[1])
                    self.positions.append(position_row(zone_id, npc_id, NPC_SPAWN_BASE + MOVE_NONE, x, z, 1, 0,
                                                       direction=direction))
            for nation, war in self.town.get("warNpcs", {}).get(zone["stem"], {}).items():
                self.build_war_npcs(zone, zone_order, nation, war, names, rows)
        self.npcs.extend(rows[npc_id] for npc_id in sorted(rows))

    def build_war_npcs(self, zone, zone_order, nation, war, names, rows):
        bx, bz = war["base"]
        tx, tz = war["towards"]
        length = math.hypot(tx - bx, tz - bz)
        fx, fz = (tx - bx) / length, (tz - bz) / length
        lx, lz = -fz, fx
        elmorad_variant = nation == "elmorad"
        posts = [("warder", offset, special) for offset, special in zip(war["warders"], war["specialTypes"]["warders"])]
        posts.append(("banner_keeper", war["bannerKeeper"], war["specialTypes"]["bannerKeeper"]))
        for role, (side, forward), special in posts:
            npc_id = self.functional_id(zone_order, role, elmorad_variant)
            rows.setdefault(npc_id, self.functional_row(npc_id, names[f"{nation}_{role}"], role, nation, 0))
            x, z = bx + fx * forward + lx * side, bz + fz * forward + lz * side
            for zone_id in zone["ids"]:
                self.positions.append(position_row(zone_id, npc_id, NPC_SPAWN_BASE + MOVE_NONE, x, z, 1, 0,
                                                   direction=facing(bx, bz, x, z), special=special))

    @staticmethod
    def split_spot(spot, names):
        for nation in ("karus", "elmorad"):
            if spot.startswith(nation + "_"):
                return nation, spot[len(nation) + 1:]
        return names.get("nation", "all"), spot

    @staticmethod
    def zone_nation(zone, zone_id):
        return "karus" if zone["ids"].index(zone_id) == 0 else "elmorad"

    def build_zones(self):
        infos, starts = [], []
        for zone in self.zones():
            for zone_id in zone["ids"]:
                default = zone["arrivals"]["default"]
                infos.append({"ServerNo": 1, "ZoneNo": zone_id, "SmdName": f"{zone['stem']}.zmap",
                              "MapName": DISPLAY_NAMES[zone_id], "InitX": default[0], "InitZ": default[1],
                              "InitY": 0})
                karus = self.home_point(zone, zone_id, "karus")
                elmorad = self.home_point(zone, zone_id, "elmorad")
                half = START_RANGE_M // 2
                starts.append({
                    "ZoneId": zone_id, "KarusX": karus[0] - half, "KarusZ": karus[1] - half,
                    "ElmoradX": elmorad[0] - half, "ElmoradZ": elmorad[1] - half,
                    "KarusGateX": 0, "KarusGateZ": 0, "ElmoGateX": 0, "ElmoGateZ": 0,
                    "RangeX": START_RANGE_M, "RangeZ": START_RANGE_M, "KarusRangeX": 0, "KarusRangeZ": 0,
                    "ElmoradRangeX": 0, "ElmoradRangeZ": 0})
        infos.sort(key=lambda row: row["ZoneNo"])
        starts.sort(key=lambda row: row["ZoneId"])
        homes = []
        for nation, nation_id in (("karus", 1), ("elmorad", 2)):
            row = {"Nation": nation_id}
            for column, zone_id in HOME_COLUMNS:
                zone = next(z for z in self.zones() if zone_id in z["ids"])
                x, z = self.home_point(zone, zone_id, nation)
                row[f"{column}X"], row[f"{column}Z"] = x, z
                row[f"{column}LX"], row[f"{column}LZ"] = START_RANGE_M, START_RANGE_M
            homes.append(row)
        return infos, starts, homes

    @staticmethod
    def home_point(zone, zone_id, nation):
        if len(zone["ids"]) > 1 and zone_id != zone["ids"][0] and nation == "karus" and "elmorad" in zone["respawn"]:
            return tuple(zone["respawn"]["elmorad"])
        if len(zone["ids"]) > 1 and zone_id == zone["ids"][0] and nation == "elmorad" and "karus" in zone["respawn"]:
            return tuple(zone["respawn"]["karus"])
        for key in ("start", "respawn"):
            if nation in zone.get(key, {}):
                return tuple(zone[key][nation])
        return tuple(zone["arrivals"]["default"])

    def build_quests(self):
        quests, targets, rewards, items = [], [], [], []
        spec = self.quests
        for quest in spec["quests"]:
            low, high = quest["levels"]
            kill = quest.get("kill", 0)
            quests.append({"Id": quest["id"], "Board": spec["boards"][quest["board"]], "Title": quest["title"],
                           "MinLevel": low, "MaxLevel": high, "Recurrence": spec["recurrence"][quest["recurrence"]],
                           "KillCount": kill, "PartyShared": kill > 0, "StartMonth": 0, "StartDay": 0,
                           "DurationDays": 0})
            exp = self.formulas.experience(low)
            if kill:
                npc_ids = []
                for target in quest["targets"]:
                    for npc_id in self.area_species[target]:
                        if npc_id not in npc_ids:
                            npc_ids.append(npc_id)
                for npc_id in npc_ids:
                    targets.append({"Id": len(targets) + 1, "QuestId": quest["id"], "NpcId": npc_id})
                gold, experience = kill * (20 + 4 * low), kill * exp * 2
                if all(t.endswith("#boss") for t in quest["targets"]):
                    gold, experience = gold * 50, experience * 30
            else:
                deliver = quest["deliver"]
                item = self.drops["familyMaterials"][deliver["family"]]
                items.append({"Id": len(items) + 1, "QuestId": quest["id"], "ItemId": item, "Count": deliver["count"]})
                gold, experience = deliver["count"] * (60 + 10 * low), deliver["count"] * exp * 4
            quest_rewards = [(spec["rewardKinds"]["gold"], 0, rnd(gold)),
                             (spec["rewardKinds"]["experience"], 0, rnd(experience))]
            quest_rewards += [(spec["rewardKinds"]["item"], extra["item"], extra["count"]) for extra in quest.get("extra", [])]
            for kind, item, count in quest_rewards:
                rewards.append({"Id": len(rewards) + 1, "QuestId": quest["id"], "Kind": kind, "ItemId": item,
                                "Count": count})
        return quests, targets, rewards, items

    def build_shops(self):
        groups = []
        for key, rule in self.shops["groups"].items():
            stock = []
            for file, bounds in (("Weapons", rule.get("weapons")), ("Armor", rule.get("armor")),
                                 ("Shields", rule.get("shields"))):
                if bounds:
                    stock += sorted(i for i, item in self.catalog.items() if item["File"] == file
                                    and bounds[0] <= item.get("Tier", 0) <= bounds[1] and item.get("Plus") == 0)
            if "potionRanks" in rule:
                low, high = rule["potionRanks"]
                for rank in range(low, high + 1):
                    stock += [self.drops["hpPotions"][str(rank)], self.drops["mpPotions"][str(rank)]]
            stock += rule.get("extras", [])
            missing = [i for i in stock if i not in self.catalog]
            if missing:
                sys.exit(f"shop {key} lists items outside the catalog: {missing}")
            groups.append({"key": key, "sellingGroup": rule["id"], "items": stock})
        return {"note": "Selling group ids the town NPCs use. SellingGroupItems.json (item data) should list these items.",
                "groups": groups}

    def validate(self):
        ids = [(row["Id"], row["IsMonster"]) for row in self.npcs]
        if len(ids) != len(set(ids)):
            sys.exit("duplicate NPC ids")
        known = {row["Id"] for row in self.npcs}
        for position in self.positions:
            if position["NpcId"] not in known:
                sys.exit(f"position names unknown NPC {position['NpcId']}")
        for row in self.drop_rows:
            for index in range(1, 8):
                item = row[f"Item{index}"]
                if item and item not in self.catalog:
                    sys.exit(f"drop {row['Index']} names item {item} outside the catalog")
        for row in self.npcs:
            if str(row["ModelId"]) not in self.models:
                sys.exit(f"NPC {row['Id']} uses model {row['ModelId']} that models.json does not record")

    def run(self):
        self.build_monsters()
        self.build_town()
        self.npcs.sort(key=lambda row: (row["IsMonster"], row["Id"]))
        self.drop_rows.sort(key=lambda row: row["Index"])
        self.validate()
        for index, position in enumerate(self.positions, start=1):
            position["Index"] = index
        infos, starts, homes = self.build_zones()
        quests, targets, rewards, items = self.build_quests()
        write_json(SEED / "Npcs.json", self.npcs)
        write_json(SEED / "NpcPositions.json", self.positions)
        write_json(SEED / "NpcItems.json", self.drop_rows)
        write_json(SEED / "ZoneInfos.json", infos)
        write_json(SEED / "StartPositions.json", starts)
        write_json(SEED / "Homes.json", homes)
        write_json(SEED / "RewardQuests.json", quests)
        write_json(SEED / "RewardQuestTargets.json", targets)
        write_json(SEED / "RewardQuestRewards.json", rewards)
        write_json(SEED / "RewardQuestItems.json", items)
        write_json(SHOPS_OUT, self.build_shops())
        names = {"npcs": {str(r["Id"]): r["Name"] for r in self.npcs if not r["IsMonster"]},
                 "monsters": {str(r["Id"]): r["Name"] for r in self.npcs if r["IsMonster"]}}
        write_json(CLIENT_NAMES, names)
        print(f"{sum(r['IsMonster'] for r in self.npcs)} monsters, {sum(not r['IsMonster'] for r in self.npcs)} NPCs, "
              f"{len(self.positions)} positions, {len(self.drop_rows)} drop tables, {len(quests)} reward quests")


if __name__ == "__main__":
    Builder().run()
