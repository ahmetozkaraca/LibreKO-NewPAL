# Rules for content agents

Goal: replace NTTGame retail content with original work so the game no longer depends on it. Never
read, copy, trace, resample or derive from retail files (`Client/assets` bake output, `Seed/Data` retail
tables, `.smd` maps, `Client/data/tables`, retail `.quest` text) to produce new content. Retail names of
existing files and numeric ids may be referenced only where the code needs an id to keep working
(item ids, placeholder model ids); record every such placeholder in `PROVENANCE.md`.

Git and workspace
- You run in your own git worktree. First: `git checkout -B content/<area> <base commit from your prompt>` (the worktree starts
  on upstream `main`, which is wrong). Commit only on that branch; never push, rebase other branches,
  stash or touch the main checkout at `C:\Users\mustafa\Desktop\LibreKO-src` except to read.
- Commit messages: short English summary in present tense, body says why. No AI attribution of any kind
  (no Co-Authored-By, no "Generated with"), no emoji. Several focused commits are fine; each must build.
- Stage with targeted paths (`git add Server Client/src Client/tests Client/assets/... Tools`), never
  `Client/project.godot`, `Client/*.cfg` or `*.import` files outside your own new asset folders.

Code rules (the project's CONTRIBUTING)
- `.cs` files: UTF-8 with BOM and CRLF. Git Bash `sed -i` breaks CRLF: edit with the Edit tool, or with
  Python (read utf-8-sig, write BOM + `\r\n`). Godot `.cfg` files have no BOM.
- No comments except a single line for a constraint the code cannot show. No `///` docs, no section
  banners, no commented-out code, no TODO, no debug prints, no unused members.
- No bare numbers in C#: ids, opcodes, sizes, limits, durations are named constants in the existing owner.
- Constructor injection; no service locator in new code. Time via `TimeProvider`.
- Client: new `.cs` scripts ship with their `.cs.uid`. Keys via `KeyBinds`, icons via `UiIcons`.
- Every behaviour change has a test. Server tests: xUnit in `Server/tests`. Client tests:
  `Client/tests/LibreKO.Tests`.

Build and test (use your own artifacts folder, other agents build at the same time)
- Server: `dotnet build Server/LibreKO.sln --artifacts-path <scratch>/<area>/srv` and
  `dotnet test Server/LibreKO.sln --artifacts-path <scratch>/<area>/srv`.
- Client: `dotnet build Client/LibreKO.csproj -p:OutputPath=<scratch>/<area>/cli/ -p:IntermediateOutputPath=<scratch>/<area>/cli/obj/`
  and `dotnet test Client/tests/LibreKO.Tests` with the same OutputPath style properties.
- `<scratch>` = `C:\Users\mustafa\AppData\Local\Temp\claude\c--Users-mustafa-Desktop-LibreKO-src\5d5f8ec3-fd5c-42b5-ab82-72ae1e152f2d\scratchpad`.
- Do not start the game servers or the Godot client; the user may be running them.

Generators
- Python 3.13 is installed with numpy and Pillow available (`pip install --user` anything else you need,
  and add it to `Tools/ContentForge/requirements.txt`). Scripts are deterministic (fixed seeds) and
  write straight into the repo paths they own. Each area has `Tools/ContentForge/<area>/build.py`
  runnable from the repo root.
- Add one row per output to `Tools/ContentForge/PROVENANCE.md` (append only your own rows).
- Godot needs a `<file>.import` next to raw files read with `FileAccess`; use the exact text
  `[remap]\n\nimporter="keep"\n` for those. Images or models loaded through `ResourceLoader`/`GD.Load`
  need a real import: prefer loading generated PNGs at runtime with `Image.LoadPngFromBuffer`, and say
  in your report which files still need the editor to import them.

Shared layout (`Tools/ContentForge/zones/design.json`)
- Zone-local metres, origin at heightmap cell (0,0), x = column, z = row, 4 m cells.
- Terrain folder per zone: `Client/assets/terrain/<stem>/` with the stems in design.json.
- Server map per zone: `Server/LibreKO.Game/Map/<stem>.zmap`.
- Warp ids: walk design.json zones in file order; inside a zone walk its gates of kind `warp_list` in
  order and their targets in order; id = firstZoneId * 100 + running index starting at 1 per zone.
- Our generated client content that is not terrain lives under `Client/assets/original/<kind>/`.

Report back (your final message): what you built, files and commands, test results with counts, what
remains retail, anything another area must do, and the commit hashes on your branch.
