# Fahrenheit load order

Widerscreen can run by itself. Neither `ff33.control` nor `yuta.fps-unlock` is required. On Fahrenheit 1.1.0 for FFX Steam build 25501027, put the following entries in `mods/loadorder` if you use the ff33 FPS-unlock fork and `ff33.control` together:

```text
xertrov.widerscreen
yuta.ffx-mods
yuta.fps-unlock
ff33.control
```

**In the launcher the list is the other way up.** Each time you press Play, Fahrenheit's launcher writes `mods/loadorder` from its mod list, from the bottom entry to the top one (checked in the source of Fahrenheit 1.1.0, `src/modmgr/src/ui/menu.cs`). So the mod that should load first, Widerscreen, goes at the **bottom** of the launcher's list, and edits made to the file by hand are lost at the next Play. Editing the file is for starting `fhstage0.exe` directly. In this page, "before" and "after" mean the order in the file.

Keep `yuta.ffx-mods` before `yuta.fps-unlock`. Keep Widerscreen before mods that consume its layout API, and keep `ff33.control` before its own consumers. The list above omits tools used only for testing.

**Why the order matters.** When two mods hook the same game function, the one later in `mods/loadorder` runs first, and Widerscreen's part runs when that mod calls the original. That is how Fahrenheit builds its hook chains. A mod listed after Widerscreen therefore works on the game's stock 16:9 coordinates, and Widerscreen applies its shift to the result. A mod listed before Widerscreen receives coordinates that Widerscreen has already shifted. This was tested live with the damage numbers below; for the other shared functions it follows from the same rule and was not tested.

## Battle damage numbers

Both Widerscreen and `ff33.control` hook the game's damage-number builder. With `ff33.control` **after** Widerscreen, its damage-number floor runs on the original 16:9 UI coordinates before Widerscreen temporarily shifts them to extend the cull bounds. That is the recommended order, especially at 4:3 or taller. The floor is still relative to the centred 16:9 UI band, not the whole client height.

The reverse order still draws the numbers, but on tall targets it can make an active floor too high. At 1440×1080, a popup that hits the floor can start about 135 px higher. This is an order-dependent offset, not a stretched number. Turning that floor off in `ff33.control` avoids it too.

The draw of the digits has its own hook. The game clips damage digits to its stock 16:9 box; Widerscreen widens that clip only while the digits are drawn and restores it afterwards.

## Values Widerscreen changes in the game's code

Nothing is patched on disk. While the picture is wider or taller than 16:9, Widerscreen changes a few values in the game's code in memory, and puts the originals back otherwise:

- in FFX: the four edge values that cull damage numbers (left and right; top and bottom for tall windows), and the edge value that hides enemy limit bars;
- in both FFX and FFX-2: the flashback filter's layer strengths (`fills.dream_alphas`), while Widerscreen draws its own filter over the whole window.

FFX-2 needs no output-aspect or damage-cull code patches (its output viewport is overridden via hook and its 3D-projected damage numbers align automatically with the widened orthographic cameras).

Before each change Widerscreen checks that the value is the one it last wrote there (the game's own at first). If another mod has changed it, Widerscreen leaves that value alone for the session and writes one line to the log; damage numbers and limit bars past the stock edges then stay hidden. Do not use a second mod that patches these values.

## Interface that Widerscreen moves

Widerscreen moves whole groups of the interface toward the edges of a wide window by shifting what the game's menu drawing code submits. A mod that changes menu or text positions itself should also be listed after Widerscreen, so that it edits the game's stock positions.

Widerscreen never shows what the stock layout hides: a group is clipped to the stock 16:9 layout before it is moved. Menu elements that another mod submits through the game's drawing code while such a group is being drawn are shifted with it, and anything outside the stock layout stays invisible.

## Switching display modes

Use the game's **Esc → System setting → Video** screen-mode control. Widerscreen's **Alt+Enter** / **F11** (`fix.altenter`, on by default) uses the game's own mode switch to toggle between windowed and the last non-windowed mode (borderless by default). Borderless goes to the monitor the window is on and renders at that monitor’s size; exclusive fullscreen stays on the primary monitor (the game switches that display’s mode itself). Returning to windowed restores the previous window position and size. A `render.width` / `render.height` override wins, and a Resolution picked on the Video page is used as picked. It does not change the game’s saved Resolution. The shortcut is inactive during movies and loading screens, while using the Esc settings menu, while a size picked on the Video page is still being applied, and when the window is minimized. The resize frame and maximize button are for windowed mode only. The fullscreen and borderless game modes use their own undecorated windows.

While Alt is held down, Widerscreen holds the Enter and keypad-Enter keys back from the game, so Alt+Enter never confirms a menu entry; unmodified F11 is held back in the same way. The keys count as released until they are let go, even when Alt is released first. A mod that reads those keys through the game's key mapping sees them released during the shortcut.

## The window

With `fix.resize` (on by default) the windowed window can be dragged by its frame and maximized, and the picture follows at the next frame. What you see during the drag depends on the desktop. KDE Wayland redraws while you drag. Under Proton on an X11 window manager that grabs the pointer during a resize (seen with Openbox), the picture follows when the drag ends. On native Windows the game's own window procedure handles the drag, so expect the same there (not tested).

With `fix.resize.remember` (on by default) the window's size and maximized state are stored in Fahrenheit's state file for the mod and restored at the next start. The stored size is dropped when the saved `render.width` / `render.height` differ from the ones in use, or when you pick a size on the Video page. The game's own Resolution is not touched. Turn `fix.resize.remember` off to disable this; that takes effect at the next start.

## The Video page

The game's Video page can make the game exit while the title screen loads when the saved Resolution is not one of the display modes the page lists. The game has this bug without Widerscreen. `fix.videopage` (on by default) guards against it in every Widerscreen mode, dependency-only mode included. It changes only the size the page shows at first. Picking that shown size applies nothing, so to switch to it, pick another size first.

## For mod authors

Game functions Widerscreen hooks that other mods are most likely to share (the full list is the `OFF_` constants for FFX and `X2_` constants for FFX-2 / Last Mission in the mod's source):

- **FFX:** `MsNumberDrawProcess` (damage numbers), `MsGetChrLimitBarFlag` (enemy limit bars), `PhyreScene_Project3DPointOntoScreen`, `TOBtlDrawDamageValue2`, `TOBtlDrawEnemyLimit`, `TOMakePktScissor`;
- **FFX-2 / Last Mission:** `PostProcessManager_setNon16By9Viewport`, `graphicGetScreenWH`, `graphicProject3D`, the 2D UI writers (`graphicDrawUIElement`, `graphicFontDraw`, `graphicFontDraw2`, variants), `MenuManager_GetMenuVertexInfo`, `PauseVertexInfo`, `battleTargetCursor` (`0x00756670`), the battle HUD and minimap guide drawers, and the four full-screen `"FrameBuffer"` effect wrappers;
- **Both games:** `Keyboard_Update` and `PInputDevice_updateMappings` (Enter while Alt is held, and unmodified F11), `PApplication_frame`, `WndProc`, `PWindowWin32Base_createWindow`, `applyScreenMode`, `Renderer_SetDisplayMode`, `FFEscMenu_initializeVideoSettingPage`, `PhyreScene_setCameraAspectRatio`, `PhyreScene_setCameraFOVy`, `PhyreScene_setResolutionScale`, `IggyMenuManager_setViewportRect`, `IggyMenu_setViewport`, `MagicFile_Load`, `graphicDrawDream` and the minimap viewport getters.
