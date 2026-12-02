# xertrov.widerscreen

A Fahrenheit mod for FINAL FANTASY X HD Remaster (Steam) that renders at any resolution, expands 3D scenes horizontally (Hor+) or vertically (Vert+) and
keeps the UI at its 16:9 proportions, anchored to the screen edges instead of stretched.

Work in progress: not yet usable.

Load Widerscreen early (before mods that change the UI).

See [Fahrenheit load order](docs/load-order.md) for using Widerscreen with `ff33.control` and the FPS-unlock fork.

In Full mode, Borderless uses the window's monitor and Fullscreen uses the primary monitor; both start on the
primary. They default to the monitor size on startup and Screen Mode changes. Set `render.width` and `render.height`
with `fix.resolution` enabled to use a smaller size. A Video Resolution pick still takes effect without an override.
Switching directly from a picked Fullscreen mode to Borderless can keep the old mode's size until the next mode
switch; return to Windowed first to use the desktop size. Returning to Windowed restores the old placement if known,
or the remembered size on the first return when enabled.

## UI anchoring (step 5)

In a wide 3D scene the HUD keeps its 16:9 size and moves toward the screen edges: battle commands and help left,
party list and turn order right, the minimap to its own corner, the blitzball HUD to the sides, the autosave icon to
the bottom right. Tall scenes keep a centred 16:9 band and move groups toward the top and bottom.
`ui.spread.auto` (default on) holds 0.75 through 43:18 (including 2560×1080 and 3440×1440), then eases to 0.5 at 32:9.
Tall scenes use a separate reciprocal-aspect curve (about 0.74 at 4:3, 0.58 at 1:1, 0.50 at 9:16). Turn it off to set `ui.spread` yourself (0 to 1).
Public API v1.3 adds `PolicyKind.Tall`, `PolicyReason.Tall3D` and live `ExtentY` in the layout API; `Box16x9`
is the centred band inside the output when tall, including a custom tall output.

## Public API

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

Known limits: a runtime patch (Widerscreen's own, or one registered through the API) is put back only when its
handle is disposed or the game exits. Fahrenheit has no unload hook, so unloading a mod leaves its patches in place.
In dependency-only mode Widerscreen changes no pixel: it answers the API and runs layout callbacks; the one
exception is the Video-page crash guard, which also runs there.
