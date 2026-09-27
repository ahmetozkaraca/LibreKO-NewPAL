# Terrain3D zones

Zones listed in `__init__.py` (`ZONES`, Moradon for now) are built here for the client's Terrain3D renderer
(`Client/addons/terrain_3d`, Terrain3D 1.0.2, MIT) instead of by `terrain/build.py`, which skips them.

```
python Tools/ContentForge/terrain3d/materials.py [--cache <dir>]     # CC0 ground materials (downloads once)
python Tools/ContentForge/terrain3d/build.py [--preview <dir>]       # zone files, after city/build.py
python Tools/ContentForge/servermap/build.py --zones zone_021         # server map from the same heights
python Tools/ContentForge/renders/render.py minimaps ground --zones zone_021 --preview <dir>
```

## Ground materials

`materials.py` downloads twelve photographic sets (ambientCG, Poly Haven, all CC0; URLs in `PROVENANCE.md`),
recentres their roughness, evens out saturation, packs them the way Terrain3D samples them (albedo RGB +
height A, OpenGL normal RGB + roughness A) at 1024 px and writes BC7 DDS files with mipmaps through a headless
Godot run (`renders/godot/pack_dds.gd`) into `Client/assets/original/ground3d/`. `materials.json` there lists
each layer: `name`, `albedo`, `normal`, `metresPerRepeat`, `tint`, `normalDepth`, `detileRotation`,
`detileShift`, the mean `color`, `source` and `license`.

## Zone files (`Client/assets/terrain/<stem>/`)

| File | Content |
|---|---|
| `terrain3d.json` | the descriptor below; its presence switches the client to Terrain3D for the zone |
| `heightmap.png` | the canonical heights, same encoding as every zone (RGBA8 bytes = little-endian float32 metres), but N = sizeM / cellSize + 1 |
| `control.png` | N x N RGBA8 whose bytes are one little-endian uint32 per vertex in Terrain3D's control format: base layer << 27, overlay layer << 22, blend (0..255) << 14, uv angle (0..15, steps of 22.5 degrees) << 10 |
| `color.png` | N x N RGBA8 Terrain3D colour map: RGB multiplies the albedo (macro variation, darker water beds and woods), A is the roughness modifier (128 neutral, lower is wetter) |
| `apron.png` | heights around the map for the land seen beyond the border walls, float PNG at `apron.cellSize` |
| `splat.png`, `ground.json` | the same ground mapped onto the classic layers, used when the Terrain3D extension is not registered |
| `water.json`, `collision.bin`, `placements.json`, `fx_placements.json` | as for every zone (see `terrain/README.md`) |

`terrain3d.json`:

```json
{"version": 1, "cellSize": 1.0, "regionSize": 512, "meshSize": 64, "meshLods": 7,
 "control": "control.png", "color": "color.png",
 "apron": {"file": "apron.png", "cellSize": 8.0, "originX": -512.0, "originZ": -512.0, "blend": 24.0,
           "baseLayer": 1, "steepLayer": 2, "slopeLow": 0.3, "slopeHigh": 0.75},
 "layers": ["grass_lush", "grass_dark", ...], "shader": {"blend_sharpness": 0.87, ...}}
```

- `layers` name entries of `materials.json`; a layer's index is its position (the ids in `control.png`).
- The client (`Terrain3DLayout`) hands Terrain3D one image set over the whole apron square, rounded up to whole
  regions and mirrored on x because Godot x is minus zone x: inside the map the heightmap vertices exactly,
  outside it the apron blended in over `blend` metres from the map edge, painted `baseLayer` with
  `steepLayer` by slope. `renders/render.py` builds the same images for the engine renders.
- `shader` values go to `Terrain3DMaterial.set_shader_param` (numbers, booleans, arrays as colours).
- `servermap/build.py` reads `cellSize` too, so the server map has the client's heights at the same resolution.

## Moradon

`moradon.py` shapes the heights, `paint.py` the ground, `build.py` writes the files. The city comes from the
city agent's `city/moradon_layout.json` through `city/cityground.py`: the ground plane inside the walls
(blended out over `blendM`), building pads (ground never above a pad's floor), street and square surfaces,
and the wall and building blockers, which go into `collision.bin` and so block the server map cells under
them. Without a layout the city is a plain walled square on the design's town.

- 1 m heights; the land rolls gently, rises to the city (plane at y 30) and to low hills along the north,
  south and west edges and at the ruins.
- The river follows the design points with a meander pinned at both bridges, 23 to 33 m wide, banks that
  are steeper on the outer bends, gravel bars on the inner ones and a 2.4 m deep channel, so there are no
  fords: the server blocks the deep middle and the river is crossed on the bridges. Bridges are
  `cf_bridge_stone` placements across the river at the design bridge points, deck 2.6 m above the water,
  with raised abutments; their decks come into `collision.bin` from the model.
- Roads follow the design roads out of the city gates with gentle bends, approach the bridges square to
  the river, are graded along a smoothed profile and sink 0.22 m below their shoulders with faint ruts.
- `out/zone_021_regions.json` publishes what other generators place into: woods (tree areas), fields
  (with furrow direction), bridges, roads, the city plateau height. Trees, bushes, rocks and grass or flower
  clutter are placed by the city agent's `city/nature.py`; this generator only paints the ground under them
  (forest floor in the woods, strip fields, meadow patches).
