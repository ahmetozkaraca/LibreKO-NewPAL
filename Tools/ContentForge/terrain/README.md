# Terrain

`build.py` turns every zone in `../zones/design.json` into the files the client loads from
`Client/assets/terrain/<stem>/`, and writes the shared ground textures to `Client/assets/original/ground/`.
Scenery models come from `../props/build.py`; run it first.

```
python Tools/ContentForge/props/build.py
python Tools/ContentForge/terrain/build.py [--zones zone_021,zone_001] [--preview <dir>]
```

Zones listed in `terrain3d/__init__.py` (Moradon) are skipped here: `terrain3d/build.py` builds them at
1 m for the Terrain3D renderer (see `terrain3d/README.md`).

The build is deterministic (seeds come from the zone stem) and fails with a list of problems when a design
point is not walkable, is under water, is inside a structure or behind a wall, cannot be reached from the
zone's default arrival, or when a town, camp, castle or arena disc is not flat (slope under 5 degrees inside
its radius). `--preview` writes a top-down PNG per zone: ground colours, hill shading, water, scenery dots,
collision walls (magenta) and design points (yellow).

## Coordinates and heights

These are the conventions the server map and every other generator must share.

- Zone-local metres. Origin at heightmap cell (0, 0); x grows with the column, z with the row; y is up.
- Cell size 4 m. A zone of `sizeM` metres has an N x N height grid with N = sizeM / 4 + 1; vertex (col, row)
  is at x = 4 col, z = 4 row.
- `heightmap.png` is the canonical height field: an RGBA8 PNG of N x N pixels whose four bytes per pixel,
  in row-major order starting at row 0, are one little-endian float32 height in metres. No offset, no
  scale. Heights are quantised to 1/64 m. Between vertices the client interpolates bilinearly
  (`TerrainGrid.SampleHeight`); the server should do the same.
- Water: each zone's `water.level` from the design is a flat plane. Dry land is always at least
  0.5 m above it; river, lake and moat beds are below it. A point is under water when the terrain there is
  below the level. Frozen lakes (Eslant) are solid ice at level + 0.3 m and are walkable.
- zone_002 also has a pond and stream on a plateau south of the lake, at y = level + 18 m (water.json lists
  them); the pond is centred at (850, 1040) with a 34 m radius and its stream runs north along x = 850 to a
  waterfall at z = 1128..1142. The pond surface is not walkable.

## Walkability

- Terrain with a slope under 40 degrees is walkable. Steeper ground (mesa cliffs, gorge walls, cave walls)
  is fenced off by vertical collision walls along the contour where the blocked field crosses 0.5; indoor
  zones (zone_032, zone_081) and the gorge (zone_061) are closed by walls along their floor outline.
- Every zone has border walls 6 m inside the map edge.
- Bridges are placements named `cf_bridge_stone` / `cf_bridge_wood`: `p` is the centre of the deck and
  `p.y` the deck height, local x runs along the bridge (length = 10 m x `s[0]`), the deck is 7 m wide.
  The walkable height on a bridge is the deck height, not the river bed below; collision.bin contains
  the deck as a floor quad plus railings.

## Files per zone

| File | Content |
|---|---|
| `heightmap.png` | height field, see above |
| `splat.png` | N x N RGBA8, one texel per height vertex: R = first ground layer, G = second layer, B = weight of the second layer (0..255), A = macro brightness (128 neutral) |
| `ground.json` | `{"version":1,"layers":[{"texture","scale","color"}]}`: layer index = position; `texture` names `Client/assets/original/ground/<texture>.png`, `scale` is metres per texture repeat, `color` the average sRGB colour (for minimaps) |
| `water.json` | the `KoWater` patch list: `tex` (`cf_river` flows, `cf_pond` is still), `cols`, `rows`, `level_y`, `verts` as `[x, y, z]` |
| `collision.bin` | `KOCL`, u32 triangle count, float32 `x, y, z` per vertex, both windings per face: structure boxes, bridge decks and railings, border walls, cliff and cave walls |
| `placements.json` | `KoObjects` list: `name`, `p`, `r` (quaternion, rotation about y only), `s`; warp stones add `e`, `et`, `b`, `n` |
| `fx_placements.json` | empty list for now |

Scenery names start with `cf_` and resolve to `Client/assets/original/objects/<name>.glb`, loaded at run
time with `GltfDocument`. A placement rotation of theta about y maps the model's local +x to zone direction
(-cos theta, sin theta) and local +z to (sin theta, cos theta).

Warp gates: every `warp_list` gate gets a `cf_warp_stone` at its `at` point with `e` = the id of the
gate's first warp (first zone id x 100 + running warp index in the zone, from 1), `et` = 5, `b` = the nation
all its targets share (1 Karus, 2 El Morad, else 0) and `n` = 0. Portals get a `cf_portal` at their `at`
point, facing the zone centre.

## Design adjustments

The generator keeps every design point but bends a few shapes around them:

- Rivers are pushed away from walled discs and design points, then smoothed (zone_002's river passes south
  of the El Morad keep, zone_071's bends around the fortress centre).
- A design point inside a lake gets an island and a bridge to the nearest shore (zone_001 lakeside,
  zone_002 lake shore).
- Every place a road crosses water gets a bridge.
