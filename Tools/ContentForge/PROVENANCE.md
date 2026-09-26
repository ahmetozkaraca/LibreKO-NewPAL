# Provenance

Every generated or imported file in the game's original content is listed here by folder, with how it
was made. Procedural output is original work of this project. Third-party assets must be CC0 or another
license that allows redistribution in a public repository; record the source URL and license.

| Output | Source | License |
|---|---|---|
| `Tools/ContentForge/zones/design.json` | written for this project | project license |
| `Server/LibreKO.Game/Map/zone_*.zmap` | `Tools/ContentForge/servermap/build.py` from our terrain heightmaps/collision and `zones/design.json` | project license |
| `Server/tests/LibreKO.Game.Tests/Fixtures/zone_900.zmap` | `Tools/ContentForge/servermap/test_build.py --write-fixture` from synthetic terrain | project license |
| `Client/assets/original/fx/tex/*.png` | procedural, `Tools/ContentForge/fx/texgen.py` via `fx/build.py` | project license |
| `Client/assets/original/fx/mesh/*.json` | procedural, `Tools/ContentForge/fx/meshgen.py` via `fx/build.py` | project license |
| `Client/assets/original/fx/*.json` (effect definitions) | composed in `Tools/ContentForge/fx/effects.py`, `named.py`, `skillmap.py` | project license |
| `Client/assets/original/fx/skills.json` | generated from `Server/LibreKO.Game/Seed/Catalog/Skills.json` by `fx/skillmap.py` | project license |
| `Client/assets/original/fx/ids.json` | written in `fx/named.py`; placeholder retail fx ids 13042, 13080, 30732, 32160 kept because client code asks for them | project license |
| Effect names `damage0_1`, `{fire,ice,lighting,poison}_sword{0_1,_tail0_1,_target0_1}`, `target_pointer`, `zone_pointer`, `region_target_{ka,el}_wizard`, `karu_levelup`, `elmo_levelup`, `warp_{ka,el}`, `stealth_cast`, `clan_rank_1`, `item_success`, `item_fail` | placeholder retail names kept as lookup keys because client code spawns them by name; content is original | project license |
| Effect names `obj_mora_fx_qy1`, `obj_mora_fx_ag1`, `obj_mora_fx_ay1` | placeholder retail names kept as lookup keys for the quest markers in `assets/npcs/role_fx.json`; content is original | project license |
| `Client/assets/original/sky/moon.png` | procedural, `Tools/ContentForge/fx/sky.py` via `fx/build.py` | project license |
