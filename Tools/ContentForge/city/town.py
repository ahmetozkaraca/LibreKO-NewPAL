"""Turns the plan's lots into buildings: row houses, shops, the inn, smithy, stable, guild hall, chapel and town hall.

Every building is composed in its own frame (front toward +z, footprint centred on the lot) and placed on the
lot with its floor at the highest city-ground point of the footprint, so the ground never shows through a
floor; a stone socle covers the step where the ground falls away.
"""
import math

from . import plan
from .compose import (BACK, FRONT, LEFT, MODULE, RIGHT, ROOF_LENGTHS, STOREY, STRUCTURE, Block, Building,
                      pick_palette, rot, to_zone)

P = "props/"
MAIN_STREETS = ("main_south", "main_north", "west_street", "east_street")
SOCLE = "Stairs_Exterior_SingleSideThick"
SOCLE_MIN = 0.08
FLOOR_LIFT = 0.05
LANTERN = P + "Lantern_Wall"
LANTERN_Y = 2.6
LANTERN_LIGHT_DROP = 0.9


def local_to_zone(origin, facing, x, z):
    psi = math.atan2(-facing[0], facing[1])
    rx, rz = rot(psi, x, z)
    return origin[0] - rx, origin[1] + rz


def on_main_street(lot):
    dx, dz = lot.door(3.0)
    for name, _, (x0, x1, z0, z1) in plan.STREETS:
        if name in MAIN_STREETS and x0 <= dx <= x1 and z0 <= dz <= z1:
            return True
    sx0, sx1, sz0, sz1 = plan.SQUARE
    return sx0 <= dx <= sx1 and sz0 <= dz <= sz1


def body(b, rng, front_w, depth, storeys, ground, upper, gable_front):
    """The main block for a lot: gable-front (ridge toward the street) or eave-front. Returns (block, face)."""
    if gable_front and front_w in ROOF_LENGTHS and depth in ROOF_LENGTHS[front_w]:
        return Block(b, rng, 0.0, 0.0, front_w, depth, storeys, ground, upper), FRONT
    span = 8 if depth >= 8 and front_w >= 8 else 6
    if front_w not in ROOF_LENGTHS[span]:
        span = 6
    blk = Block(b, rng, 0.0, depth / 2 - span / 2, span, front_w, storeys, ground, upper, yaw=math.pi / 2)
    return blk, LEFT


def front_slots(rng, n, door, window_p=0.75):
    kinds = ["window" if rng.random() < window_p else "wall" for _ in range(n)]
    if door is not None:
        kinds[door] = "door"
    return kinds


def dress_block(blk, face, rng, storeys, balcony_p=0.3, vine_p=0.3, chimney_p=0.65, dormer_p=0.45):
    n = blk.modules(face)
    if storeys >= 2 and rng.random() < balcony_p:
        k = rng.randrange(1, storeys)
        start = rng.randrange(n)
        width = min(n - start, rng.choice([1, 2, 2, 3]))
        mods = list(range(start, start + width))
        kinds = front_slots(rng, n, None, 0.8)
        kinds[mods[len(mods) // 2]] = "balcony_door"
        blk.set_slots(face, k, kinds)
        blk.balcony(face, k, mods, rng.choice(["Cross", "Simple"]))
    if rng.random() < chimney_p:
        blk.chimney(rng.choice([-1, 1]), rng.uniform(-blk.length / 2 + 1.2, blk.length / 2 - 1.2),
                    rng.choice(["Prop_Chimney", "Prop_Chimney2"]))
    if blk.yaw != 0.0 and blk.span >= 6 and blk.length >= 8 and rng.random() < dormer_p:
        count = max(1, int(blk.length // 5))
        step = blk.length / (count + 1)
        blk.dormers(-1, [-blk.length / 2 + step * (i + 1) for i in range(count)])
    if rng.random() < vine_p:
        for _ in range(rng.choice([1, 2])):
            blk.vine(face, rng.randrange(storeys), rng.randrange(n))


def house(lot, rng):
    b = Building("house", palette=pick_palette(rng))
    main = on_main_street(lot)
    storeys = rng.choice([2, 3, 3]) if main else rng.choice([2, 2, 3])
    ground = rng.choice(["stone", "stone", "plaster_base"])
    blk, face = body(b, rng, lot.front, lot.depth, storeys, ground, "plaster", rng.random() < 0.55)
    n = blk.modules(face)
    blk.set_slots(face, 0, front_slots(rng, n, rng.randrange(n), 0.7))
    blk.build()
    dress_block(blk, face, rng, storeys)
    return b


TRADE_PROPS = {
    "weapons": [("WeaponStand", -1.6, 1.4, 0.3), ("Sword_Bronze", -1.6, 1.25, 0.0), ("Shield_Wooden", 1.8, 0.35, 1.2),
                ("Barrel", 2.2, 1.2, 0.0), ("Axe_Bronze", 2.4, 1.6, 0.4)],
    "armour": [("Dummy", -1.8, 1.4, 0.2), ("Dummy", 2.0, 1.3, -0.3), ("Shield_Wooden", -2.6, 0.4, 1.2),
               ("Crate_Metal", 2.8, 0.8, 0.1)],
    "potions": [("Shelf_Small_Bottles", -2.0, 0.55, 0.0), ("Cauldron", 2.0, 1.3, 0.0), ("Barrel", 2.9, 0.8, 0.5),
                ("Vase_2", -3.0, 1.1, 0.0)],
    "goods": [("Crate_Wooden", -2.2, 0.9, 0.2), ("Barrel", 2.0, 0.9, 0.0), ("Bag", 2.6, 1.6, 0.8),
              ("FarmCrate_Apple", -2.0, 1.8, 0.0), ("FarmCrate_Carrot", 1.3, 1.8, 0.3)],
    "cloth": [("Table_Large", -1.8, 1.2, 0.0), ("Bag", 1.8, 1.0, 0.6), ("Pouch_Large", -1.8, 1.2, 0.0),
              ("Chest_Wood", 2.0, 1.9, 0.0)],
}
PROP_HEIGHT = {"Sword_Bronze": 0.55, "Pouch_Large": 0.75}
SIGN = {"weapons": "Banner_1", "armour": "Banner_2", "potions": "Banner_2", "goods": "Banner_1", "cloth": "Banner_2"}


def props_at_front(b, front_z, props):
    for name, x, out, yaw in props:
        b.add(P + name, x, PROP_HEIGHT.get(name, 0.0), front_z + out, yaw)


def lantern(b, x, y, z, yaw=0.0):
    b.add(LANTERN, x, y, z, yaw)
    dx, dz = rot(yaw, 0.0, 0.55)
    b.lights.append((x + dx, y - LANTERN_LIGHT_DROP, z + dz))


def shop(lot, rng):
    b = Building("shop", palette=pick_palette(rng))
    trade = lot.extra.get("trade", "goods")
    storeys = rng.choice([2, 3])
    blk, face = body(b, rng, lot.front, lot.depth, storeys, rng.choice(["stone", "plaster_base"]), "plaster",
                     gable_front=lot.front <= 8)
    n = blk.modules(face)
    door = n // 2
    kinds = ["Wall_Plaster_Window_Wide_Flat" if blk.ground != "stone" else "Wall_UnevenBrick_Window_Wide_Flat"
             for _ in range(n)]
    kinds[door] = "door"
    blk.set_slots(face, 0, kinds)
    blk.build()
    for i in range(n):
        x, z, yaw = blk.module_point(face, i)
        wx, wz = rot(blk.yaw, x, z)
        wx, wz = blk.cx + wx, blk.cz + wz
        insert = "Window_Wide_Flat1"
        if i != door:
            b.add("village/" + insert, wx, 0.0, wz, blk.yaw + yaw)
            b.add("village/Roof_Wooden_2x1", wx, 2.05, wz, blk.yaw + yaw)
    front_z = lot.depth / 2
    dx = (door - (n - 1) / 2) * MODULE
    b.add(P + SIGN[trade], dx + 1.2, 3.4, front_z + 0.05, 0.0)
    lantern(b, dx - 1.0, LANTERN_Y, front_z + 0.05)
    props_at_front(b, front_z, TRADE_PROPS[trade])
    dress_block(blk, face, rng, storeys, balcony_p=0.25, dormer_p=0.5)
    return b


def smithy(lot, rng):
    b = Building("smithy", palette=pick_palette(rng, roof="brown", wood="dark"))
    blk = Block(b, rng, -2.0, 0.0, 6, lot.depth, 2, "stone", "stone")
    blk.set_slots(FRONT, 0, ["window", "door", "window"])
    blk.set_slots(RIGHT, 0, ["Wall_UnevenBrick_Door_Round"] + ["wall"] * (blk.modules(RIGHT) - 1))
    blk.build()
    blk.chimney(1, -lot.depth / 4, "Prop_Chimney2")
    x0 = 1.0
    for z in range(int(lot.depth / 2) - 1, -int(lot.depth / 2), -2):
        b.add("village/Roof_Wooden_2x1", x0 + 2.0, 2.2, z, -math.pi / 2)
    for z in (lot.depth / 2 - 0.3, -lot.depth / 2 + 0.3):
        b.add("village/Corner_Exterior_Wood", x0 + 3.6, 0.0, z, 0.0, scale=[1.0, 0.8, 1.0])
    b.add("village/Prop_Chimney2", x0 + 2.4, 0.0, -lot.depth / 2 + 1.2, 0.0, scale=[1.2, 1.0, 1.2])
    b.lights.append((x0 + 2.4, 1.2, -lot.depth / 2 + 2.2))
    b.add(P + "Anvil_Log", x0 + 2.2, 0.0, 0.5, 0.4)
    b.add(P + "Whetstone", x0 + 2.4, 0.0, 3.0, -0.3)
    b.add(P + "WeaponStand", x0 + 2.3, 0.0, lot.depth / 2 + 0.8, 0.0)
    b.add(P + "Bucket_Metal", x0 + 3.2, 0.0, -1.5, 0.0)
    b.add(P + "Barrel", x0 + 1.4, 0.0, -2.4, 0.0)
    b.add(P + "Chain_Coil", x0 + 2.8, 0.0, 1.8, 0.0)
    b.add(P + "Workbench", x0 + 1.5, 0.0, 2.2, math.pi / 2)
    b.add(P + "Sword_Bronze", x0 + 2.3, 0.55, lot.depth / 2 + 0.8, 0.0)
    b.add(P + "Banner_1", -2.0 + 2.2, 3.4, lot.depth / 2 + 0.05, 0.0)
    lantern(b, -3.4, LANTERN_Y, lot.depth / 2 + 0.05)
    return b


def inn(lot, rng):
    b = Building("inn", palette=pick_palette(rng, roof="brown", plaster="cream", wood="dark"))
    blk = Block(b, rng, 0.0, lot.depth / 2 - 4.0, 8, 14, 3, "stone", "plaster", yaw=math.pi / 2)
    n = blk.modules(LEFT)
    kinds = ["window"] * n
    kinds[n // 2] = "door"
    blk.set_slots(LEFT, 0, kinds)
    blk.set_slots(LEFT, 1, ["window", "window", "balcony_door", "window", "balcony_door", "window", "window"])
    blk.build()
    blk.balcony(LEFT, 1, list(range(1, n - 1)), "Cross")
    blk.chimney(1, -4.0, "Prop_Chimney")
    blk.chimney(1, 4.5, "Prop_Chimney2")
    blk.dormers(-1, [-4.0, 0.0, 4.0])
    back = Block(b, rng, 0.0, -lot.depth / 2 + 2.0, 4, 6, 2, "stone", "plaster", yaw=math.pi / 2)
    back.build()
    front_z = lot.depth / 2
    b.add(P + "Banner_1", 1.4, 3.6, front_z + 0.05, 0.0)
    lantern(b, -1.3, LANTERN_Y, front_z + 0.05)
    lantern(b, 5.0, LANTERN_Y, front_z + 0.05)
    for x in (-4.5, 4.0):
        b.add(P + "Table_Large", x, 0.0, front_z + 2.6, 0.0)
        b.add(P + "Bench", x, 0.0, front_z + 1.8, 0.0)
        b.add(P + "Bench", x, 0.0, front_z + 3.4, math.pi)
        b.add(P + "Mug", x - 0.3, 0.83, front_z + 2.6, 0.0)
        b.add(P + "Mug", x + 0.4, 0.83, front_z + 2.5, 1.0)
    b.add(P + "Barrel", -6.3, 0.0, front_z + 0.8, 0.0)
    b.add(P + "Barrel", -5.6, 0.0, front_z + 0.6, 0.7)
    b.add(P + "Barrel_Holder", 6.2, 0.0, front_z + 0.9, 0.0)
    return b


def guild_hall(lot, rng):
    b = Building("guild_hall", palette=pick_palette(rng, roof="slate", stone="sand"))
    blk = Block(b, rng, 0.0, lot.depth / 2 - 4.0, 8, 14, 3, "stone", "stone", yaw=math.pi / 2)
    n = blk.modules(LEFT)
    kinds = ["window"] * n
    kinds[n // 2] = "door"
    blk.set_slots(LEFT, 0, kinds)
    blk.build()
    blk.dormers(-1, [-4.5, 0.0, 4.5])
    blk.chimney(1, 3.0)
    front_z = lot.depth / 2
    for x in (-4.0, 4.0):
        b.add(P + "Banner_2" if x < 0 else P + "Banner_1", x, 6.3, front_z + 0.05, 0.0)
    lantern(b, -1.5, LANTERN_Y, front_z + 0.05)
    lantern(b, 1.5, LANTERN_Y, front_z + 0.05)
    b.add(P + "Crate_Metal", 5.6, 0.0, front_z + 0.9, 0.2)
    b.add(P + "Chest_Wood", -5.8, 0.0, front_z + 0.8, -0.2)
    return b


def stable(lot, rng):
    b = Building("stable", palette=pick_palette(rng, roof="brown"))
    blk = Block(b, rng, 0.0, 0.0, lot.front, lot.depth, 1, "plaster_base", "plaster")
    arch = ["Wall_Arch"] * blk.modules(FRONT)
    blk.set_slots(FRONT, 0, arch)
    blk.set_slots(RIGHT, 0, ["Wall_Arch"] * blk.modules(RIGHT))
    blk.build()
    front_z = lot.depth / 2
    b.add("village/Prop_Wagon", 3.0, 0.0, front_z + 5.0, 1.2)
    b.add(P + "Bucket_Wooden_1", -1.5, 0.0, front_z + 1.0, 0.0)
    b.add(P + "Barrel", -2.8, 0.0, front_z + 0.8, 0.0)
    b.add(P + "Bag", 1.5, 0.0, front_z + 0.9, 0.6)
    b.add(P + "Rope_2", 5.0, 0.02, 1.0, 0.0)
    for i in range(6):
        b.add("village/Prop_WoodenFence_Single", lot.front / 2 + 1.2 + (i % 3) * 2.0, 0.0,
              front_z + 1.0 + (i // 3) * 7.0, 0.0)
    return b


def scale_building(b, s):
    for p in b.pieces:
        p.x, p.y, p.z = p.x * s, p.y * s, p.z * s
        p.scale = [c * s for c in p.scale]
    for bx in b.boxes:
        bx.x, bx.z, bx.hx, bx.hz, bx.y0, bx.y1 = bx.x * s, bx.z * s, bx.hx * s, bx.hz * s, bx.y0 * s, bx.y1 * s
    b.doors = [(x * s, z * s, yaw) for x, z, yaw in b.doors]


CHAPEL_SCALE = 1.25


def chapel(lot, rng):
    b = Building("chapel", palette=pick_palette(rng, roof="slate", stone="sand"))
    s = CHAPEL_SCALE
    half = lot.depth / 2 / s
    nave = Block(b, rng, -2.2, half - 7.0, 6, 14, 2, "stone", "stone")
    for face in (LEFT, RIGHT):
        for k in range(2):
            nave.set_slots(face, k, ["Wall_UnevenBrick_Window_Thin_Round" if (i + k) % 2 == 0 else "wall"
                                     for i in range(7)])
    nave.set_slots(FRONT, 0, ["wall", "door", "wall"])
    nave.set_slots(FRONT, 1, ["wall", "Wall_UnevenBrick_Window_Wide_Round", "wall"])
    nave.set_slots(BACK, 0, ["wall", "Wall_UnevenBrick_Window_Thin_Round", "wall"])
    nave.set_slots(BACK, 1, ["wall", "wall", "wall"])
    nave.build()
    tower = Block(b, rng, 2.8, half - 3.0, 4, 4, 5, "stone", "stone")
    for k in range(5):
        for face in (FRONT, LEFT, RIGHT, BACK):
            window = k >= 1 and (k % 2 == 1 or k == 4)
            tower.set_slots(face, k, ["Wall_UnevenBrick_Window_Thin_Round", "Wall_UnevenBrick_Window_Thin_Round"]
                            if window else ["wall", "wall"])
    tower.build_walls()
    tower.put("Roof_Tower_RoundTiles", 0.0, 5 * STOREY, 0.0)
    tower.collider()
    scale_building(b, s)
    lantern(b, -2.2 * s - 1.6, LANTERN_Y + 0.4, lot.depth / 2 + 0.05)
    lantern(b, -2.2 * s + 1.6, LANTERN_Y + 0.4, lot.depth / 2 + 0.05)
    return b


TOWN_HALL_LIFT = 0.4


def town_hall(lot, rng):
    b = Building("town_hall", palette=pick_palette(rng, roof=None, stone="sand", plaster="cream", wood="dark"))
    b.lift = TOWN_HALL_LIFT
    front = lot.depth / 2
    hall = Block(b, rng, 0.0, front - 11.0, 8, 14, 3, "stone", "stone", yaw=math.pi / 2)
    hall.set_slots(LEFT, 0, ["window", "window", "none", "none", "none", "window", "window"])
    hall.set_slots(LEFT, 1, ["window", "balcony_door", "none", "none", "none", "balcony_door", "window"])
    hall.set_slots(LEFT, 2, ["window", "window", "none", "none", "none", "window", "window"])
    hall.build()
    hall.balcony(LEFT, 1, [0, 1], "Cross")
    hall.balcony(LEFT, 1, [5, 6], "Cross")
    hall.chimney(1, 5.0, "Prop_Chimney")
    hall.chimney(1, -5.0, "Prop_Chimney")
    for side in (-1, 1):
        wing = Block(b, rng, side * 9.0, front - 11.0, 4, 8, 2, "stone", "plaster")
        wing.set_slots(FRONT, 0, ["window", "window"])
        wing.set_slots(FRONT, 1, ["window", "window"])
        wing.skip_faces.add(LEFT if side > 0 else RIGHT)
        wing.build()
    tower = Block(b, rng, 0.0, front - 3.0, 6, 6, 5, "stone", "stone")
    tower.set_slots(FRONT, 0, ["window", "door", "window"])
    tower.set_slots(FRONT, 1, ["window", "Wall_UnevenBrick_Window_Wide_Round", "window"])
    for k in range(2, 5):
        for face in (FRONT, LEFT, RIGHT):
            tower.set_slots(face, k, ["wall", "Wall_UnevenBrick_Window_Thin_Round", "wall"] if k != 3
                            else ["wall", "wall", "wall"])
    tower.skip_faces.add(BACK)
    tower.build_walls()
    tower.put("Roof_Tower_RoundTiles", 0.0, 5 * STOREY, 0.0, scale=1.5)
    tower.collider()
    for x in (-2.0, 0.0, 2.0):
        b.add("village/Stairs_Exterior_Straight", x, -1.0 + TOWN_HALL_LIFT, front + 1.0, 0.0,
              scale=[1.0, 1.0, 1.0])
    lantern(b, -2.2, LANTERN_Y, front + 0.05)
    lantern(b, 2.2, LANTERN_Y, front + 0.05)
    for x in (-5.0, 5.0):
        b.add(P + "Banner_1" if x < 0 else P + "Banner_2", x, 6.3, front - 7.0 + 0.05, 0.0)
    return b


ARCHETYPES = {"house": house, "shop": shop, "smithy": smithy, "inn": inn, "guild_hall": guild_hall,
              "stable": stable, "chapel": chapel, "town_hall": town_hall}


def socle(b, lot, drop):
    if drop < SOCLE_MIN:
        return
    hw, hd = lot.front / 2, lot.depth / 2
    sides = [((-hw, hd), (1.0, 0.0), (0.0, 1.0)), ((hw, -hd), (-1.0, 0.0), (0.0, -1.0)),
             ((hw, hd), (0.0, -1.0), (1.0, 0.0)), ((-hw, -hd), (0.0, 1.0), (-1.0, 0.0))]
    for (sx, sz), (dx, dz), (nx, nz) in sides:
        length = lot.front if dz == 0 else lot.depth
        yaw = math.pi / 2 if dz == 0 else 0.0
        for i in range(int(round(length / MODULE))):
            x, z = sx + dx * (MODULE * i + 1), sz + dz * (MODULE * i + 1)
            b.add("village/" + SOCLE, x + nx * 0.2, -1.0, z + nz * 0.2, yaw)


def build(rng):
    items, boxes, lights, buildings, pads, points = [], [], [], [], [], []
    doors = {}
    for lot in plan.lots():
        corners = lot.corners()
        heights = [plan.ground_y(x, z) for x, z in corners]
        b = ARCHETYPES[lot.kind](lot, rng)
        floor = max(heights) + FLOOR_LIFT + b.lift
        socle(b, lot, floor - min(heights))
        for it in to_zone(b, (lot.x, lot.z), lot.facing):
            it[2] += floor
            if not it[0].startswith(P):
                it[6] |= STRUCTURE
            items.append(it)
        for x, y, z in b.lights:
            zx, zz = local_to_zone((lot.x, lot.z), lot.facing, x, z)
            lights.append((zx, floor + y, zz))
        for box in b.boxes:
            pts = []
            for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                lx, lz = rot(box.yaw, sx * box.hx, sz * box.hz)
                pts.append([round(c, 3) for c in local_to_zone((lot.x, lot.z), lot.facing, box.x + lx, box.z + lz)])
            boxes.append({"polygon": pts, "y0": round(floor - 1.0, 3), "y1": round(floor + box.y1, 3),
                          "kind": lot.kind})
        poly = [[round(x, 3), round(z, 3)] for x, z in corners]
        buildings.append({"name": lot.name or f"{lot.kind}_{len(buildings)}", "kind": lot.kind, "polygon": poly,
                          "floorY": round(floor, 3), "facing": list(lot.facing)})
        pads.append({"polygon": poly, "y": round(floor - FLOOR_LIFT, 3)})
        if lot.name:
            doors[lot.name] = [round(c, 2) for c in lot.door(1.6)]
    surfaces = [{"name": "square", "surface": "paving", "polygon": [list(p) for p in plan.rect_poly(plan.SQUARE)]}]
    surfaces += [{"name": n, "surface": s, "polygon": [list(p) for p in plan.rect_poly(r)]} for n, s, r in plan.STREETS]
    for name, at in doors.items():
        points.append({"name": name, "at": at})
    return {"items": items, "boxes": boxes, "lights": lights, "buildings": buildings, "pads": pads,
            "surfaces": surfaces, "points": points, "doors": doors, "lots": plan.lots()}
