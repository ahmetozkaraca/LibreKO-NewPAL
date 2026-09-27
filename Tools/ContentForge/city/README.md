# City

Moradon (zone 21) is built from the Quaternius MegaKits (CC0): buildings from the Medieval Village MegaKit,
props from the Fantasy Props MegaKit, vegetation and rocks from the Stylized Nature MegaKit. The brief is
`MORADON.md`.

```
python Tools/ContentForge/city/build.py [--kits <folder holding the three MegaKit folders>]
python Tools/ContentForge/terrain/build.py --zones zone_021      # ground plane, surfaces, collision from the layout
python Tools/ContentForge/city/render.py --out <dir> [--only aerial,square] [--light noon]
python Tools/ContentForge/city/imports.py                        # Godot .import files for the kit pieces
```

| Module | Role |
|---|---|
| `plan.py` | street plan in zone metres: wall polygon, gates, streets, square, building lots |
| `compose.py` | kit grid (2 m wall modules, 3 m storeys), `Block` bodies with gabled roofs, doors, windows, balconies, dormers, chimneys |
| `fortify.py` | curtain walls, towers, gatehouses |
| `town.py` | lots to buildings (houses, shops, inn, smithy, stable, guild hall, chapel, town hall) |
| `dressing.py` | market, fountain, lanterns, benches, gardens and fences |
| `nature.py` | trees, bushes, rocks, flowers and grass for the whole zone, farmland outside the walls |
| `kit.py` | kit sources, piece bounds from the glTF accessors, the copy into `Client/assets/original/kits` |
| `cityground.py` | what `terrain/build.py` takes from the layout |

## `moradon_layout.json` (for the terrain and server map)

Zone metres, x = heightmap column * 4 (east), z = heightmap row * 4 (north).

- `ground.plane`: the city ground is `y = plane.y + slope[0] * (x - origin[0]) + slope[1] * (z - origin[1])`
  inside `ground.applyInside` (the wall polygon) and `matchOutsideM` beyond it, blended to the natural terrain
  over `blendM`. Buildings stand on it; every building floor is at the highest plane point of its footprint.
- `ground.pads`: building footprints with their floor `y`; the ground inside a pad must not rise above it.
- `surfaces`: polygons with the ground material to paint: `paving` (square), `cobble` (streets), `dirt` (lanes).
- `walls`, `gates`: wall centre line, thickness and height; gate centres, outward direction and passage width.
- `buildings`: footprint polygon, kind, floor height and facing of every building.
- `blockers`: oriented boxes (`polygon` of four corners, `y0`, `y1`) for walls, towers, gatehouses and
  buildings. They go into `collision.bin`, which also blocks the server map cells behind them.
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
