# xertrov.widerscreen

A standalone Fahrenheit mod for FINAL FANTASY X HD Remaster (Steam build 25501027, Fahrenheit alpha12). It renders
at any size, shows 3D scenes Hor+, and moves the UI to the screen edges without stretching it. The design, steps and
acceptance criteria are in the brief: `/data/projects/ff33/docs/brief/ultrawide/brief.md`.

## Where things live

This repo holds the mod's code, its tests, the player docs (README, settings, load order, known limits), the API
reference (`docs/api.md`) and the sample mod it is written from (`samples/`).
Everything about the game itself lives in ff33 (`/data/projects/ff33`), which links back here as `mod/widerscreen`:

- Game facts you find (addresses, which code reads which constant, per-scene results, culling, HUD placement) go in
  `ff33/research/ffx/yyyy-mm-dd-slug.md`, with an address and a confidence for each fact. The UEWASM wide1 lane reads
  and writes the same notes.
- Symbols, the Ghidra MCP, reference clones, launch scripts and the test instance rules come from ff33 too. Read
  `ff33/AGENTS.md` for its toolchain, `tmc` instance and achievement-block rules. They apply here.

## Rules

- The mod ID `xertrov.widerscreen` is permanent. Keep it as the assembly name, the manifest ID and the settings
  namespace.
- The module's full type name `Xertrov.Widerscreen.WiderscreenModule` is permanent too: Fahrenheit keys every setting
  id and the lang folder on it, and consumers find the module with `FhModuleHandle<WiderscreenModule>`. Renaming the
  class or its namespace silently resets every player's settings and breaks every consumer.
- The public API (`src/Xertrov.Widerscreen/Api/`) is additive only within a major version: new enum values, new
  init-only properties, new types. Records that may grow have no positional constructor or `Deconstruct`.
- The mod stands alone. It references only Fahrenheit, never an ff33 project, and it works beside `ff33.control` and
  the fps-unlock fork.
- `samples/Xertrov.Widerscreen.Sample` is a consumer like any other mod: it uses the public API only (no
  `Xertrov.Widerscreen` type outside `Api` except the module type, no reflection, no `InternalsVisibleTo`), and its
  publish folder holds no `xertrov.widerscreen.dll` (the reference is compile-only). `docs/api.md` shows its code:
  each snippet is a `// docs:<id>` region of the sample, and a test fails when the two differ. Edit the sample, then
  run `python3 -I scripts/docs-snippets.py` to rewrite the page.
- Ship code only. Game files and extracted assets stay in the player's install.
- The upstream is `origin`, github.com/clankercode/ffx-widerscreen. Push `main` after each feature merges into it.
  Commit messages carry no AI attribution or co-author lines. Any GitHub issue, PR or comment starts "Posted by an AI agent on behalf of Max
  (XertroV)."
- Lane work goes in a worktree: `git worktree add /data/ff33-wt/widerscreen -b lane/widerscreen`.
