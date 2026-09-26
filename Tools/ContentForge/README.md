# ContentForge

Generators for the game's original content: terrain, server maps, sky and effects, UI art, and game data.
Nothing here reads files from a retail game installation or from `Client/assets` bake output. Every
output is produced from these sources, from the zone design in `zones/design.json`, or from assets
listed in `PROVENANCE.md` with their license.

Requirements: Python 3.10+, `pip install -r requirements.txt`.

| Folder | Produces |
|---|---|
| `zones/` | `design.json`, the zone layout every other generator reads |
| `terrain/` | `Client/assets/terrain/zone_*/`: heightmap, ground splat and layers, water, collision, scenery placements |
| `props/` | procedural scenery models under `Client/assets/original/objects/` |
| `servermap/` | `Server/LibreKO.Game/Map/zone_*.zmap` from the same terrain |
| `fx/` | `Client/assets/original/fx/` effect definitions and textures, and `Client/assets/original/sky/` |
| `ui/` | cursors, target symbol, item icons, the warp list |
| `renders/` | engine renders with Godot: minimaps, menu backgrounds, warp images |
| `data/` | item, skill, NPC and spawn tables for the server seed and the client |

Each folder has its own entry script; `python Tools/ContentForge/build_all.py` runs them all in dependency order
from the repo root (`--skip-renders` leaves out the Godot renders).
