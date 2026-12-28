# Notes for Fahrenheit mod authors: patches, rendering, hooks, testing

These are the lessons from building Widerscreen that the `ffx-mod-skills` plugin (0.3.0) does not cover. That plugin
already covers hooks, `FhCallHandle`, modules, settings and packaging; read it first. Everything here is for FFX
Steam build 25501027, first written on Fahrenheit alpha12 and carried over to 1.1.0 (§13 lists what changed). FFX.exe addresses are VAs (image base 0x400000); a Fahrenheit offset is
VA − 0x400000. Game facts behind these notes are in ff33 `research/ffx/2026-12-02-widerscreen-*.md` (index:
`2026-12-02-widerscreen-index.md`).

## 1. Hook lifetime

- `hook()` only **queues** a hook during `init`. Fahrenheit installs every queued hook after all modules'
  `init` have run (`FhEnvironment.boot` → `chain_finalize`), and nobody sees that result. A MinHook failure is
  therefore invisible to `hook()`'s return value.
- On the first game update, check each hook: `at<T>(off).chain_from(h_x).fnptr != null` means it was installed. Log
  one error that names the function (name + VA). Leave a feature off if a hook it needs is missing; never run half
  of a feature (Widerscreen leaves wide 3D off unless all its hooks are installed, so the output slot is never
  widened without the hook that undoes it).
- A hook cannot be added after `init`, so a chain never changes once the game runs. Resolve the next link once and
  keep it in a field (`_next ??= at<T>(off).chain_from(h_x).fnptr!`); see §3.
- Fahrenheit has no unload hook. Anything you change (patches, window styles) stays until the game exits unless you
  undo it yourself while running.
- Fahrenheit constructs every module before any `init` runs. A consumer listed earlier may call your API from its own
  `init`, before your `init`. Make your API work lazily from first use (Widerscreen's patch registry is created on
  first use behind a lock, so whoever asks first gets the same state).

## 2. Hook order between mods

- When two mods hook one function, the mod **later** in `mods/loadorder` runs **first**; the earlier mod's hook runs
  when the later one calls the original. A mod listed after you sees the game's stock arguments; a mod listed before
  you sees what you changed. Write this down for every function you share (Widerscreen: `docs/load-order.md`).
- If your hook changes an argument or global and restores it, restore it after the original returns on every path,
  including exceptions. The digit clip, for example, is widened only while the digits draw.
- Prefer hooks that always chain. A hook that skips the original removes every mod listed before you from that chain.

## 3. Cost of per-frame hooks

- UI and draw hooks run hundreds to thousands of times a frame (every menu quad, every glyph). In a per-call hook,
  avoid `chain_from`, `FhCallHandle` lookups, locks, LINQ, allocations, string formatting and logging; they are
  measurable at that rate.
- Cache every next link and every callee's entry in a field on first use. Widerscreen enforces this with a source-scan
  test (`UiWideTests.every_hook_call_uses_a_cached_link`), so the rule survives later edits.
- Fast path first: when the feature is off or the scene is stock 16:9, call the original right away.
- Measure frames, not functions. Widerscreen's `dev.hook_timing` logs frame-time percentiles per steady state
  (`FrameStats.Pure.cs`); a microbenchmark of one lookup told us nothing about frames.
- Log once per change of state, never per frame.

## 4. Code patches (writing bytes into FFX.exe)

Every patch goes through one helper (`CodePatch` in `PatchRegistry.Pure.cs`; the memory side is
`WiderscreenModule.Patches.cs`). The rules it enforces:

1. **Expected bytes.** Store the game's original bytes for the site, plus the opcode bytes that must flank it (for
   `cmp eax, imm32`: `3D` before the immediate; for `cmp ebx, imm32 / ja`: `81 FB` before and `77` after). Write only
   when they match. This catches a different build, a wrong address and another mod's patch.
2. **Write only over your own value.** Keep what you last wrote. Before each write, check that the site still holds
   it (the original at first). If another writer changed it, mark the site *Refused* for the session, log one line
   and never touch it again.
3. **Restore only if ours.** Put the original back only while the site still holds your value.
4. **Page protection.** `VirtualProtect` to `PAGE_EXECUTE_READWRITE` (keep execute: the thread running that code
   must not fault), write, then put the old protection back. `VirtualProtect` reports only the first page's old
   protection, so split a write that crosses a page boundary and restore each page separately.
5. **Instruction cache.** After writing code, call `FlushInstructionCache(GetCurrentProcess(), at, len)`.
6. **Overlap.** Reserve each site's whole range (flanking bytes included) in one registry and refuse overlapping
   ranges, including ranges another mod registers. Keep patches inside the image (`SizeOfImage` from the PE header).
7. **Data vs code.** A float or int in the game's writable `.data` needs no protection change; an aligned 4-byte
   store is enough. Code needs all of the above.
8. **List them.** Log every patch once (id, owner, VA, status), and let other mods query them (Widerscreen's
   `IWiderscreenPatches`).

Prefer a hook to a patch when a hook can do it: a hook chains with other mods; two patches on one site cannot.

## 5. Rendering and threads

- FFX renders on its own thread (PRenderThread, thread entry 0x00616010). The game thread submits; the render thread
  draws later. Do not change scene or camera state from the render thread, and do not read render-side state from
  the game thread without a sync.
- `syncRender` 0x005bc3f0 (cdecl, no arguments) waits for the render thread. Call it before changing anything the
  render thread may be reading: render targets, scene size, post-process targets. The game's own resize order (in
  `PApplication_frame` 0x00627940) is: submit, `syncRender`, `FFXApplication_resize` 0x0042f9a0, then cameras and UI.
  Copy that order.
- To pass data to the render thread (for example to an ImGui overlay or a D3D draw), publish one immutable object
  through a `volatile` field, and only when it changes. Never share mutable structs between the threads.
- An ImGui overlay that only shows information should draw to a draw list (`GetBackgroundDrawList` /
  `GetForegroundDrawList`, as Widerscreen does) or pass `ImGuiWindowFlags.NoInputs`. While ImGui wants the mouse or
  keyboard, Fahrenheit skips the game's whole input update (`runtime/imgui.cs`, `h_pinput`), so a plain window under the
  pointer stops the Esc menu and battle input (found by ffx-draw3d, 2026-12-04).
- Read the camera, projection and scene-target size live each frame. Resizes, room changes, battle start, Alt+Enter
  and Widerscreen change them. The scene target is not the window size, and it is not 16:9 while Widerscreen is
  active.
- Facts so far: `g_PhyreScene` 0x00ccb9d8 (+0xdc main camera, +0x10dd0/+0x10dd4 scene target, +0x10cc
  PostProcessManager); camera +0x34 projection, +0x74 view-projection; `PostProcessManager_setNon16By9Viewport`
  0x00698750 copies the scene target to the window; swap-chain format 0x1c (`R8G8B8A8_UNORM`). Draw order within a
  frame, the depth buffer (D24S8, standard Z cleared to 1.0) and the matrix layout are in ff33
  `research/ffx/2026-12-03-d3d11-frame-depth-matrices.md`. To draw your own 3D into the scene, use or read the
  [xertrov.draw3d](https://github.com/clankercode/ffx-draw3d) mod and its `docs/modding-notes.md` (render-thread callbacks, depth, MSAA, GPU timing); it
  follows Widerscreen's wide and tall views (checked live 2026-12-03).

## 6. The window and Proton

- The game's window procedure stages each `WM_SIZE`; `PApplication_frame` commits the latest at the next frame. A
  resize therefore takes effect on the next frame, not during the message.
- Drag-resize behaviour depends on the desktop under Proton: KDE Wayland redraws during the drag; an X11 window
  manager that grabs the pointer (Openbox) delivers the size only when the drag ends. Do not count on frames during a
  drag.
- Exclusive fullscreen is the game's own switch and stays on the primary monitor. Borderless is a window, and Wine
  sizes it to the monitor it is on.
- Change window styles (`WS_THICKFRAME`, `WS_MAXIMIZEBOX`) only on the game's own windowed window, never on a hosted,
  supplied, borderless or fullscreen one, and change them again after each screen-mode change (the game recreates or
  restyles the window).
- Under Wine, test what Windows would do but expect differences; write down which platform each finding came from.

## 7. An API for other mods

- Version it (`ApiMajor`, `ApiMinor`). Within a major version, only add: new members, new enum values, new init-only
  properties. Records that may grow get no positional constructor (adding a parameter breaks callers).
- Keep a text snapshot of the public surface and fail a test when it changes without a version bump
  (`tests/.../api-1.4.txt`).
- Consumers must keep working when your mod is absent: find the module with `FhModuleHandle<T>` and check it.
- Ship a sample consumer that uses only the public API, and build your docs' code snippets from it, with a test
  that fails when docs and sample differ (`scripts/docs-snippets.py`).
- Registrations return handles; disposing a handle undoes the registration exactly once.

## 8. Settings and player docs

- Give each setting a tier (Widerscreen's `settings.tiers.json`: standard / advanced / dev) and test that every
  setting has one. Players see the standard tier first.
- Make changes take effect live when possible, and say in the setting's text when one needs a restart.
- Keep the README for players (what, install, settings, load order, known limits, bug report). Addresses and hook
  names go in a separate doc or the research notes.

## 9. Testing without the game

- Put the logic in `*.Pure.cs` files with no Fahrenheit or game types: geometry, policy, patch rules, state machines.
  Keep the module files thin: they read memory, call the pure code and write results.
- Put memory behind an interface (`IPatchMemory`) so tests run every patch rule on byte arrays.
- Use source-scan tests for rules a type system cannot express: cached hook links, the sample using only the public
  API, every setting having a tier.
- Run the tests in CI on every push; they need no game.

## 10. Live checks

- Test on a scratch tmc instance with its own saves, never a player's. Reach a scene by loading a save or a room
  jump, not by playing to it.
- For each check, decide in advance what you will see if it works (a screenshot, a log line, a readout), take it at
  a fixed spot, and compare with the stock game at the same spot.
- Log enough to tell from the log alone what happened: one line per state change with sizes, policy and reason.
- Check at more than one aspect ratio (16:9, 21:9, 32:9, 4:3), in battle and on the field, windowed and
  borderless.

## 11. Address provenance

- Every address constant carries the VA, the function's name, its calling convention, and where it was verified
  (`OFF_SYNC_RENDER = 0x1BC3F0; // 0x005bc3f0 cdecl(): PRenderThread sync`).
- Every game fact goes in a research note with the address and a confidence: verified (seen in Ghidra or measured
  live), inferred, or web claim. Re-verify a web claim or an address from another mod before you hook it.
- Name the build. An address is valid for Steam build 25501027 only; a patch's expected bytes catch a different one.

## 12. A JIT crash under Fahrenheit alpha12 (found by ffx-draw3d, 2026-12-03)

- Alpha12's Stage 0 debugger continues every first-chance exception with a code below 0xC0000000. On x86, clrjit
  gives up on a hard full-opt compile by raising its own exception 0x02345678 and catching it, then recompiling
  with MinOpts. Under Stage 0 that raise is continued instead, and the JIT loops into a 1 MB stack overflow on
  whichever thread was compiling, often the render thread. Fixed upstream in eea6013 (#388, 2026-10-29), which is
  in Fahrenheit 1.0.0 and later.
- Seen with the game's x86 .NET 10.0.15 runtime: a method with two or more inlined CsWin32 COM wrapper calls
  (`ctx->X()`, `p->Release()`) plus one in a branch, or three or more in a row, falls back to MinOpts and crashes
  the game. Raw vtable calls through function pointers of the same shape compile fine. Widerscreen uses no
  CsWin32 and calls through raw function pointers.
- To check a DLL without the game: call `RuntimeHelpers.PrepareMethod` on each method with
  `DOTNET_TieredCompilation=0`, `DOTNET_JitStdOutFile` and `DOTNET_JitDisasmSummary=1` set, then search the summary
  for `MinOpts`. Pre-JIT the render-thread path at `init` too, so a fallback shows up at load, not mid-frame.

## 13. Moving a mod from Fahrenheit alpha12 to 1.1.0 (2026-12-28)

- Build with `Fahrenheit.Sdk/1.1.0` and the .NET 11 SDK. Fahrenheit's support guide: a mod never works across
  major versions, may work across minor versions, and always works across hotfixes.
- `FhSettingNumber<T>` is now `FhSettingNumber`, a `double`: pass `integers_only: true` for whole numbers and
  `precision: 2` for steps of 0.05 (the default shows one decimal). `FhSettingText` is gone; use
  `FhSettingEnumChoice<T>`, which is saved as the member's name in SNAKE_CASE.
- Setting ids gained a `.settings` part: `{module type}.settings.{id}`. Rename the lang keys (`settings.name`,
  `settings.{id}.name`, `settings.{id}.desc`, `settings.{id}.values.{Member}.name`), or the menu shows raw ids. Values
  saved by alpha12 are not read.
- The F7 menu draws one line and clips it: at its 16:9 size a setting name has room for about 23 characters and the help
  line for about 90.
- The game is paused while F7 is open (no `PreUpdate`), so a setting read in the update applies when the menu closes.
- `PostOpenSaveMenu` and `PostCloseSaveMenu` are internal now. `FhApi.Saves.impl_get_system_mode(out mode)` says whether
  the save screen is up (`NULL` = closed). The built-in soft reset left Fahrenheit for the separate EFP mod.
