# Provenance

Every generated or imported file in the game's original content is listed here by folder, with how it
was made. Procedural output is original work of this project. Third-party assets must be CC0 or another
license that allows redistribution in a public repository; record the source URL and license.

| Output | Source | License |
|---|---|---|
| `Tools/ContentForge/zones/design.json` | written for this project | project license |
| `Client/assets/original/cursors/` (7 PNG + `cursors.json`) | procedural, `Tools/ContentForge/ui/build.py cursors` | project license |
| `Client/assets/original/target/target_symbol_plane_0..4.png` | procedural, `Tools/ContentForge/ui/build.py target`; file names keep the plane numbering the code uses | project license |
| `Client/assets/original/icons/items/*.png` (285 families) | procedural, `Tools/ContentForge/ui/build.py icons`, chosen from catalog fields (style, class, slot, tier, grade, role, use), never from names or retail art | project license |
| `Client/assets/original/icons/items/index.json` | `build.py icons`; keys are the curated catalog item ids (placeholder ids the server and client still use) | project license |
| `Client/assets/original/warp/warps.json` | `build.py warps` from `zones/design.json`; ids follow the AGENTS.md warp rule | project license |
| `Client/assets/original/warp/<stem>_<arrival>.png` | `build.py warps`, software render of our generated terrain (written once the terrain exists) | project license |
| `Client/assets/terrain/<stem>/minimap.webp` (design zones) | `build.py minimaps`, top-down render of our generated terrain | project license |
| `Client/assets/backgrounds/` (login, loading, nation_select, closing, launcher, splash) | `build.py backgrounds`, software render of our generated terrain, no text or logos; replaces the old files when run | project license |
