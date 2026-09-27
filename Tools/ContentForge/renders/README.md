# Renders

Engine renders of the original zones, made with Godot 4.7 from the same files the client loads: the
terrain folders (`heightmap.png`, `splat.png`, `ground.json`, `water.json`, `placements.json`), the ground
layers in `Client/assets/original/ground`, the client's own `Client/shaders/terrain_blend.gdshader` and the
`cf_*.glb` scenery loaded at run time with `GLTFDocument`, placed with the client's transform rules.

```
python Tools/ContentForge/renders/render.py [minimaps] [backgrounds] [warps] [stage] [--zones zone_021,zone_001]
    [--godot C:\Users\mustafa\Desktop\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe]
    [--preview <dir>]
```

Without step names it runs every step. Each zone is one Godot run of `godot/render.gd` in the small
project under `godot/`; Godot opens a 64 px borderless window placed off-screen and renders into a
`SubViewport`, so nothing on the desktop is captured and the game client is never started.

| Step | Output |
|---|---|
| `minimaps` | `Client/assets/terrain/<stem>/minimap.webp`, 2048 x 2048 orthographic top-down, north up: u = x / extent, v = 1 - z / extent (what `MiniMap` samples), with a keep `.import` because `MiniMap` reads it raw |
| `backgrounds` | the 16 files in `Client/assets/backgrounds/` at their existing sizes, rendered at 2x and downsampled; their `.import` files are left alone (the editor re-imports them) |
| `warps` | `Client/assets/original/warp/<img>.png` at 162 x 186 for every image stem in `warps.json` (from `Tools/ContentForge/ui/build.py warps`), each with a keep `.import` because `WarpData` reads it raw |
| `stage` | with `--preview` only: the character select view of each nation (`CharStage` in the client) |
| `ground` | with `--preview` only: `ground_<stem>_<view>.png` close-ups, river and bridges, city and aerial views of the Terrain3D zones (`GROUND_VIEWS` in `shots.py`) |

Zones with `terrain3d.json` are rendered through Terrain3D: `render.py` builds the images the client hands it
(heights, control and colours over the apron, as `Terrain3DLayout` does), copies `Client/addons/terrain_3d`
into `godot/addons/` (ignored) and registers the extension, and the water uses the client's own
`water.gdshaderinc` with the parameters `Water.cs` sets (`CLIENT_WATER`).

Cameras live in `shots.py` (backgrounds and the character select spots, which must match
`Client/src/Ui/CharStage.cs`) and light and sky presets in `lights.py`. `godot/sky.gdshader` and
`godot/water.gdshader` are render-only; the terrain uses the client shader unchanged.
