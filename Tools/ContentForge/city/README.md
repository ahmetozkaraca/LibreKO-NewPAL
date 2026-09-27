# City

Moradon (zone 21) is built from the Quaternius MegaKits (CC0): buildings from the Medieval Village MegaKit,
props from the Fantasy Props MegaKit, vegetation and rocks from the Stylized Nature MegaKit. The brief is
`MORADON.md`.

Rebuild order (the terrain reads the layout, the city reads what the terrain publishes):

```
python Tools/ContentForge/city/build.py [--kits <folder holding the three MegaKit folders>]
python Tools/ContentForge/terrain3d/build.py                     # ground, collision from the layout, regions
python Tools/ContentForge/city/build.py                          # again: woods, fields, bridges, farm pads
python Tools/ContentForge/servermap/build.py --zones zone_021
python Tools/ContentForge/data/build_npcs.py
python Tools/ContentForge/city/imports.py                        # Godot .import files for the kit pieces
python Tools/ContentForge/renders/render.py minimaps --zones zone_021
python Tools/ContentForge/city/render.py --out <dir> [--only aerial,square] [--light noon]
```

The kits are read from `--kits` (default: the `LIBREKO_KITS` environment variable, else the downloads folder
the pieces were first taken from). The city reads `terrain3d/out/zone_021_regions.json` for the woods, the
fields and the bridge decks, and the zone's heightmap for grounding farm buildings and keeping vegetation off
water and roads.

| Module | Role |
|---|---|
| `plan.py` | street plan in zone metres: wall polygon, gates, streets, square, building lots |
| `compose.py` | kit grid (2 m wall modules, 3 m storeys), `Block` bodies with gabled roofs, doors, windows, balconies, dormers, chimneys |
| `fortify.py` | curtain walls, towers, gatehouses |
| `town.py` | lots to buildings (houses, shops, inn, smithy, stable, guild hall, chapel, town hall) |
| `dressing.py` | market, fountain, lanterns, benches, courtyard gardens and trees, gate posts |
| `bridges.py` | timber decks on stone piers with fences and lamps on the terrain's bridge decks |
| `country.py` | fences, crop rows and farmsteads for the terrain's fields; the two ruins |
| `nature.py` | trees, bushes, rocks, flowers and grass for the whole zone |
| `kit.py` | kit sources, piece bounds from the glTF accessors, the copy into `Client/assets/original/kits` |
| `cityground.py` | what `terrain3d/build.py` (and `terrain/build.py` for classic zones) take from the layout |

## `moradon_layout.json` (for the terrain and server map)

Zone metres, x east (heightmap column), z north (heightmap row), y up.

- `ground.plane`: the city ground is `y = plane.y + slope[0] * (x - origin[0]) + slope[1] * (z - origin[1])`
  inside `ground.applyInside` (the wall polygon) and `matchOutsideM` beyond it, blended to the natural terrain
  over `blendM`. Buildings stand on it; every building floor is at the highest plane point of its footprint.
- `ground.pads`: building footprints with their floor `y`; the ground inside a pad must not rise above it.
- `surfaces`: polygons with the ground material to paint: `paving` (square), `cobble` (streets), `dirt` (lanes).
- `walls`, `gates`: wall centre line, thickness and height; gate centres, outward direction and passage width.
- `buildings`: footprint polygon, kind, floor height and facing of every building.
- `blockers`: oriented boxes (`polygon` of four corners, `y0`, `y1`) for walls, towers, gatehouses,
  buildings, farm buildings, ruin walls and the fountain. They go into `collision.bin`, which also blocks the
  server map cells behind them.
- `points`: the door spot of every named building (where its NPC stands).

## `Client/assets/terrain/zone_021/city.json` (for the client)

```json
{"version": 1, "pieces": ["village/Wall_Plaster_Straight", ...],
 "items": [[piece, x, y, z, yaw, [sx, sy, sz], flags], ...], "lights": [[x, y, z], ...]}
```

`piece` indexes `pieces`, each resolving to `res://assets/original/kits/<kit>/<Name>.gltf`. Position in zone
metres; `yaw` in radians about y with the placement convention of `placements.json` (local +x goes to zone
direction (-cos yaw, sin yaw)). Flags: 1 = `y` is an offset above the terrain, 2 = structure (casts shadows,
drawn far). `lights` are lantern positions.
