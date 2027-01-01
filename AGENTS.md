# xertrov.widerscreen

A standalone Fahrenheit mod for FINAL FANTASY X and X-2 HD Remaster (including Last Mission; Steam build 25501027,
Fahrenheit 1.1.0+). It renders at any size, shows 3D scenes Hor+ (wider windows) and Vert+ (taller windows), and
moves the UI to the screen edges without stretching it. The design, steps and acceptance criteria are in the brief:
`/data/projects/ff33/docs/brief/ultrawide/brief.md`, and FFX-2 reverse-engineering notes are in
`/data/projects/ff33/research/ffx/2027-01-01-widerscreen-ffx2.md`.

`README.md` is written for players: what it does, requirements, install, settings, load order, known limits and how
to report a bug. Addresses, hook names, API version history and the other details behind it are not for that page:
they go here, in `docs/api.md`, in `docs/load-order.md` or in the ff33 research notes.

## Where things live

This repo holds the mod's code, its tests, the player docs (README, settings, load order, known limits), the API
reference (`docs/api.md`), the sample mod it is written from (`samples/`) and the README's web-sized screenshots
(`docs/images/`). `docs/modding-notes.md` holds the lessons for other Fahrenheit mod authors (patches, rendering
and threads, hook order and cost, testing, address provenance); update it when one of those rules changes here.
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

## Details behind the README

The README summarises the following for players. When behaviour changes, change both.

### Display modes in Full mode

In Full mode, Borderless uses the window's monitor and Fullscreen uses the primary monitor; both start on the
primary. They default to the monitor size on startup and Screen Mode changes. Set `render.width` and `render.height`
with `fix.resolution` enabled to use a smaller size. A Video Resolution pick still takes effect without an override.
Switching directly from a picked Fullscreen mode to Borderless can keep the old mode's size until the next mode
switch; return to Windowed first to use the desktop size. Returning to Windowed restores the old placement if known,
or the remembered size on the first return when enabled.

### UI anchoring and spread

In a wide 3D scene the HUD keeps its 16:9 size and moves toward the screen edges: battle commands and help left,
party list and turn order right, the minimap to its own corner, the blitzball HUD to the sides, the autosave icon to
the bottom right. Tall scenes keep a centred 16:9 band and move groups toward the top and bottom.
`ui.spread.auto` (default on) holds 0.75 through 43:18 (including 2560×1080 and 3440×1440), then eases to 0.5 at 32:9.
Tall scenes use a separate reciprocal-aspect curve (about 0.74 at 4:3, 0.58 at 1:1, 0.50 at 9:16). Turn it off to set
`ui.spread` yourself (0 to 1).
Public API v1.3 adds `PolicyKind.Tall`, `PolicyReason.Tall3D` and live `ExtentY` in the layout API; `Box16x9`
is the centred band inside the output when tall, including a custom tall output.

### Public API versions

Other Fahrenheit mods read what Widerscreen does and take part in it through `Xertrov.Widerscreen.Api`. The module
is `Xertrov.Widerscreen.WiderscreenModule`; its version is `ApiVersion` (`ApiMajor`, `ApiMinor`, `Text`). Check
`ApiMajor == 1 && ApiMinor >= N` for the members you use, and keep working when Widerscreen is not loaded.

The reference is [docs/api.md](docs/api.md): a section for each thing a mod does (referencing Widerscreen, reading
the screen, placing an overlay, moving a HUD group, forcing pillarbox, hooking next to Widerscreen, patches), with
every example taken from the sample mod in [samples/](samples/Xertrov.Widerscreen.Sample).

- 1.0: the state (`WiderscreenState`: render size, 16:9 box, UI region, policy and reason, scene kind) with the
  events `StateChanged`, `Resized`, `PolicyChanged`, `SceneChanged`; coordinate helpers between the game's UI spaces
  and screen pixels; the UI group ids.
- 1.1: `PolicyReason.Wide3DFixOff`.
- 1.2: the layout layer (`IWiderscreenLayout`: a callback moves, rescales, re-anchors or hides a UI group).
- 1.3: `PolicyKind.Tall`, `PolicyReason.Tall3D`, live `ExtentY`, `ResolutionSource.Window`.
- 1.4: `WiderscreenState.IsWide`; `IWiderscreenPolicy.ForcePillarbox` (keep a scene at 16:9 on request);
  `IWiderscreenPatches` (every runtime patch listed, `Find`, `Register` for a patch of your own) with `PatchRequest`,
  `PatchInfo`, `PatchStatus`, `PatchKind` and `WiderscreenPatchIds`; `IWiderscreenHooks.CurrentUiGroup` (the UI group
  being drawn); `UiGroupCaps`, `UiGroups.Capabilities` and `UiGroups.NaturalAnchor`; `Coordinates.AnchorShiftPx` and
  the `ToScreen` / `FromScreen` overloads with an anchor on each axis and a spread.

Members are never removed or changed within 1.x, so code written for 1.0 builds against 1.4; behaviour changes are
listed in the CHANGELOG under Changed.

### API and patch limits

A runtime patch (Widerscreen's own, or one registered through the API) is put back only when its handle is disposed
or the game exits. Fahrenheit has no unload hook, so unloading a mod leaves its patches in place.
In dependency-only mode Widerscreen changes no pixel: it answers the API and runs layout callbacks; the one
exception is the Video-page crash guard, which also runs there.

### README screenshots

The files in `docs/images/` are web copies of the promo shots; the full-size originals stay out of git. The originals
are the PNGs in `~/served-html/ff33/widerscreen/promo/originals/` on Max's machine (the gallery's `manifest.json` sits
next to them and its captions say what each shot is), captured on 2026-12-02 on build `239eaf8` with Widerscreen's
default settings and the game's graphics at maximum. Recipe, applied by a throwaway script: at most 1600 px wide (the
hero 1500 px: the only way it stays under 350 KB), the stock shot scaled to the wide shot's height so the pair lines
up, JPEG quality 85 (4:4:4, the hero 4:2:0), each file under 350 KB, at most 7 files, alt text on every use. A new
shot starts as an original in that gallery.
