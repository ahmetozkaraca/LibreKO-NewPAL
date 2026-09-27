# Moradon v2 brief

The first procedural pass looked like a toy. Moradon is rebuilt as a living, semi-realistic medieval trade
city from real asset kits, on Godot terrain (Terrain3D), before any other zone is touched. It takes ideas
from the classic game (a neutral trade town at the heart of the map, a river to the east, gates to the
nations) but copies nothing.

## Look
- Semi-realistic medieval MMORPG: PBR textures, weathered stone and timber, warm plaster, tiled roofs, soft
  shadows, depth fog, lush but believable vegetation. No flat colours, no primitive shapes, no toy scale.
- Buildings come from the Quaternius Medieval Village MegaKit, props from the Fantasy Props MegaKit,
  vegetation and rocks from the Stylized Nature MegaKit (all CC0, Standard editions). Ground is Terrain3D
  with photographic CC0 PBR materials (ambientCG / Poly Haven): grass, meadow, dirt path, cobblestone,
  paving, rock, riverbed, mud.
- Downloaded kits (read-only source): `<scratch>/assets_dl/` (Medieval_Village_MegaKit, Fantasy_Props_MegaKit,
  Stylized_Nature_MegaKit, each with glTF, Textures, License_Standard.txt, previews). Terrain3D 1.0.2 (MIT):
  `<scratch>/t3d/addons/terrain_3d`.

## City
- Walled city of roughly 240 x 200 m on a gentle rise west of the river, centred near (512, 512). Stone
  curtain walls with towers; four gates (north, south, west, and east towards the bridges).
- Market square at the heart: paved, a fountain or well, market stalls and carts with goods, banners,
  lanterns, benches, crates, barrels, sacks.
- Shops with readable fronts, each a proper two or three storey building with a ground-floor shop, its
  own props and an NPC at the door: weaponsmith (forge, anvil, weapon racks), armourer, alchemist/potion
  shop, general goods, tailor, inn/tavern (innkeeper = warehouse), guild hall (clan registrar), chapel with
  a tower (healer), town hall on the square (gatekeeper and warp stone in front), a notice board (quest
  board).
- Streets: a main street from the south gate to the square, a street to the east gate and bridges, side
  lanes and alleys; houses with balconies, shutters, chimneys, vines, fences and small gardens; a stable
  yard with a wagon near the south gate; guard posts at the gates.
- Outside the walls: farmland with fences, a few farmsteads, paths, the river with two bridges, woods and
  meadows. The level-1 to 34 spawn areas in `zones/design.json` stay where they are and must remain open
  ground.

## Contracts
- Heights: whatever the client renders, the server `.zmap` for zone 21 is generated from the same height
  data (see `servermap/README.md`); terrain resolution may be finer than 4 m if both sides agree.
- NPC spots in `zones/design.json` (zone 21 `npcSpots`, `arrivals`, `start`, `respawn`, gate `at`) move to
  the new shop doors and plaza; after moving them rerun `data/build_npcs.py` and `servermap/build.py`.
- Everything in the kits keeps its CC0 origin recorded in `PROVENANCE.md`; ship only the pieces used.
