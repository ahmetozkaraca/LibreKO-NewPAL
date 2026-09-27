# servermap

Builds the server's zone maps, `Server/LibreKO.Game/Map/<stem>.zmap`, from our own terrain and
`zones/design.json`. No retail `.smd` file is read or needed.

```
python Tools/ContentForge/servermap/build.py              # every zone whose heightmap exists
python Tools/ContentForge/servermap/build.py --zones zone_021 zone_001
python Tools/ContentForge/servermap/test_build.py         # generator tests on synthetic terrain
python Tools/ContentForge/servermap/test_build.py --write-fixture   # refresh the server test fixture
```

Inputs per zone: `Client/assets/terrain/<stem>/heightmap.png` (required; zones without it are skipped
with a message), `Client/assets/terrain/<stem>/collision.bin` (optional) and, for Terrain3D zones,
`terrain3d.json`, whose `cellSize` is the heightmap's cell size (4 m otherwise). The server loads a map
through the zone's `SmdName` column in `ZoneInfos.json`, which must name the file, e.g.
`"SmdName": "zone_021.zmap"`. Zones that share a stem (11 and 12 share `zone_011.zmap`) load one
shared map.

## File format, version 1

All numbers little-endian. Coordinates are zone-local metres, the same units the server keeps in
`UserSession.X/Z` (the wire carries them times 10). x grows with the heightmap column, z with the row.

| Offset | Type | Field |
|---|---|---|
| 0 | `char[4]` | magic `ZMAP` |
| 4 | `u32` | version, `1` |
| 8 | `u32` | `N`, vertices per side (`sizeM / cellSize + 1`) |
| 12 | `f32` | cell size in metres: `4.0`, or the zone's Terrain3D `cellSize` (Moradon: `1.0`) |
| 16 | `f32[N*N]` | vertex heights, row-major, index `z * N + x` (same order as `heightmap.png`) |
| 16 + 4N² | `u16[(N-1)*(N-1)]` | cell tiles, row-major, index `cellZ * (N-1) + cellX` |
| ... | `u32` | `L`, JSON length in bytes |
| ... | `u8[L]` | UTF-8 JSON document, described below |

Nothing follows the JSON. The playable area is `0 <= x, z < (N-1) * cellSize`.

### Height

A cell `(cx, cz)` is split along the diagonal from vertex `(cx+1, cz)` to `(cx, cz+1)`, exactly like
the client terrain mesh (`TerrainMesher`). With `fx, fz` the position inside the cell (0..1):

- `fx + fz <= 1`: `h = h00 + (h10 - h00) * fx + (h01 - h00) * fz`
- otherwise: `h = h11 + (h01 - h11) * (1 - fx) + (h10 - h11) * (1 - fz)`

where `hXZ` is the vertex at `(cx + X, cz + Z)`.

### Tiles

| Value | Meaning |
|---|---|
| `0` | walkable |
| `1` | blocked for monsters and position skills (players are held by the movement validator, not tiles) |
| `>= 2` | event tile: a portal from the JSON `portals` list with that `event`, or else a row of the zone's `GameEvents` table with that `EventNum`. Event tiles are not walkable for monsters. |

The generator blocks a cell when its steepest edge rises more than 40 degrees (the terrain generator's walkable limit), when all four corners
sit more than 1.2 m under the zone's water level and no flat collision surface above the water (a
bridge deck over water) covers it, when a collision triangle steeper than the client's floor limit (normal
y below 0.5) rises at least 1 m above the ground crossing it, or when its centre lies under a flat
collision face over dry ground that is more than 4 m above all the ground under it (the top of a building,
wall or tower box, so footprints are blocked and not only their outlines). Every design point (arrivals, starts,
respawns, NPC spots, warp gates, safe-area centres, arena exits) is kept walkable, with a warning if the terrain
had blocked it. Portal cells are those whose centre lies within 6 m of the portal's `at`.

### JSON document

```json
{
  "stem": "zone_021",
  "zoneIds": [21],
  "objects":  [ { "index": 2101, "type": 5, "belong": 0, "controlNpcId": 1, "status": 0,
                  "posX": 512.0, "posY": 18.2, "posZ": 560.0, "name": "warp_stone" } ],
  "warps":    [ { "warpId": 2101, "group": 1, "name": "Karus Hold", "announce": "", "fee": 0,
                  "zone": 1, "x": 420.0, "z": 440.0, "radius": 0.0, "nation": 1,
                  "minLevel": 35, "maxLevel": 255 } ],
  "portals":  [ { "event": 2, "name": "eslant_pass", "zone": 11, "x": 140.0, "z": 512.0,
                  "nation": 1, "minLevel": 60, "maxLevel": 255, "at": [1920.0, 1920.0], "radius": 6.0 } ],
  "safeAreas": [ { "x": 512.0, "z": 512.0, "radius": 95.0, "nation": 0 } ],
  "arenas":   [ { "kind": 2, "x": 128.0, "z": 128.0, "radius": 60.0, "exitX": 128.0, "exitZ": 60.0, "name": "ring" } ]
}
```

- `objects`: map object events (the server's `ObjectEvent`). `type` 5 is a warp gate; the client clicks
  it by `index`, and the server lists the warps whose `group` equals the gate's `controlNpcId`.
  `belong` is the nation allowed to use it, 0 for both. Other object types (0 bind, 1 gate, 3/4 levers,
  7 remove-bind, 8 anvil) use the same fields.
- `warps`: warp-list destinations. `zone` is the destination zone id, `x`/`z` the arrival in the
  destination's metres, `radius` a random spread around it, `nation` 0 for everyone, `fee` in gold.
  A traveller outside `nation` or `minLevel..maxLevel` is refused with the warp list's result code,
  on top of the destination zone's own entry rules. Gates and warp keepers only list the warps of the
  traveller's nation. `instanceSet` other than 0 opens a private dungeon room instead of a plain zone
  change: the traveller and party members beside them enter a new room of `zone` holding the spawns
  whose `Room` equals the set.
- `portals`: walk-in zone changes. Stepping on a cell whose tile equals `event` moves the player to
  `zone` at `x`/`z`, if `nation` and the level range allow it and the destination zone's entry rules
  do; otherwise the player gets a notice and may retry after a few seconds. `at`/`radius` record
  where the generator painted the event cells.
- `safeAreas`: circles where players cannot fight. `nation` 0 shields everyone and stops anyone
  inside from attacking; a nation's own area shields that nation and stops an enemy standing in it
  from attacking. From design.json `safeAreas` (optional `"nation": "karus"|"elmorad"`).
- `arenas`: free-for-all rings. `kind` 2 is a personal arena (everyone inside may fight everyone),
  `kind` 1 a party arena (party members are spared). A player who dies inside respawns near
  `exitX`/`exitZ`. From design.json features of kind `arena` (`"party": true` for kind 1); the exit
  is the feature's `exit`, else the zone's first respawn point outside the ring, else 4 m past the
  ring's south edge. Two rings of the same kind in one zone count as one arena.
- `stem`, `zoneIds`, object `name`, portal `at`/`radius`, arena `name`: informational, for tools and
  the client; the server ignores unknown fields.

### Numbering

- Warp ids: walk design.json zones in file order; inside a zone walk its `warp_list` gates in order and
  their targets in order; `warpId = firstZoneId * 100 + n`, `n` counting from 1 per zone.
- A `warp_list` gate is object `index` = the id of its first warp, and its warp `group` and the object's
  `controlNpcId` are the gate's position among the zone's `warp_list` gates, from 1. A warp keeper NPC
  offers the same list when its NPC `Group` equals that number.
- Portal events: `2 + n` for the zone's n-th `portal` gate (from 0).
- Warp names come from the target's `name`, else the destination zone's `name`, else a feature named
  like the arrival, else the destination's first castle_town/town/castle feature, else `Zone <id>`.
