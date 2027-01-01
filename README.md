# Widerscreen

Widerscreen is a mod for **FINAL FANTASY X and X-2 HD Remaster** (Steam, including **Last Mission**) that lets both
games fill any screen shape. On an ultrawide or super-ultrawide monitor, 3D scenes show more to the left and right
instead of black bars. In a tall or portrait window, they show more above and below. The interface keeps its normal
16:9 size and shape and moves toward the screen edges instead of stretching. It runs on the
[Fahrenheit](https://github.com/fahrenheit-crew/fahrenheit) mod framework.

[Visit the Widerscreen site](https://widerscreen.ffx.xk.io) for screenshots, setup and the latest download.

![Besaid Village at 3440 × 1440 with Widerscreen: the village and the slopes around it fill an ultrawide screen](docs/images/besaid-3440x1440.jpg)

*Besaid Village at 3440 × 1440. Without the mod, the game shows this as a 16:9 picture with black bars at the sides.*

## Stock and Widerscreen, side by side

| Stock game, 1920 × 1080 | Widerscreen, 3440 × 1440 |
|:---:|:---:|
| ![Djose Highroad at 1920 × 1080 without Widerscreen](docs/images/djose-stock-1920x1080.jpg) | ![Djose Highroad at 3440 × 1440 with Widerscreen: the same view, with more of the cliffs and water at the sides](docs/images/djose-3440x1440.jpg) |

The same spot on Djose Highroad, from the same save. Both pictures show the same vertical view. The wide one adds
more of the scene at each side.

## What it does

- **Any resolution.** Widerscreen renders at any size, including ones the game's own Video page does not list:
  2560 × 1080, 3440 × 1440, 5120 × 1440, or an odd size of your own. Borderless and fullscreen start at your
  monitor's full size. The game's saved Resolution setting is never changed.
- **Wide 3D scenes (Hor+).** Fields, battles and in-engine story scenes fill a window that is wider than 16:9. The
  camera keeps the vertical view it has at 16:9 and shows more to the sides.
- **Tall 3D scenes (Vert+).** In a window that is taller than 16:9 (4:3, square or portrait), those scenes show
  more above and below, without losing anything at the sides.
- **An interface that is not stretched.** When a scene is widened, the interface would stretch with it. Widerscreen
  keeps the HUD, menus, text and minimap at their 16:9 size and shape instead. Damage numbers and target cursors
  stay on their targets, even far out in the added strips.
- **The HUD at the screen edges.** In a wide scene, the battle command window (and help text in FFX) moves toward the
  left edge, the party list (and turn-order list in FFX) toward the right edge, the field minimap to its own corner,
  the blitzball HUD to the sides (FFX) and the autosave icon to the bottom right. In a tall scene these groups move
  toward the top and bottom. Everything else (message and choice windows, menus, subtitles, Overdrive timers) stays
  where it is. How far the groups move is chosen for you (see [Settings](#settings)).
- **Full-screen effects cover the whole screen.** The dimming behind menus and message windows, the flashback
  filter, pause/menu scene snapshots in FFX-2, and the backdrop of the Esc menu no longer stop at the 16:9 middle.
  Beside the FFX main menu page, the background art is enlarged, blurred and darkened to fill the sides.
- **A resizable window.** In windowed mode you can drag the window by its frame or maximize it, and the game renders
  at the new size. Widerscreen remembers that size for the next start.
- **Alt+Enter / F11.** Switch between windowed and borderless (or fullscreen, if that was your last full-screen mode)
  with one key press.
- **A crash guard for the game's Video page.** At a resolution the Video page does not list, the game itself can
  close with error `0xC0000409` while the title screen loads. Widerscreen prevents that.

| Battle: the HUD at the edges (3440 × 1440) | A story scene in the 3D engine (3440 × 1440) |
|:---:|:---:|
| ![A battle on Macalania Road at 3440 × 1440: the command window at the lower left, the party's status at the lower right and the turn order at the upper right, with the wide scene between them](docs/images/macalania-3440x1440.jpg) | ![A story scene inside the Crusaders Lodge at Besaid at 3440 × 1440, with its subtitle in the centre](docs/images/event-3440x1440.jpg) |

| The main menu keeps its size (3440 × 1440) | A 32:9 screen (5120 × 1440) |
|:---:|:---:|
| ![The main menu at 3440 × 1440: the menu page keeps its 16:9 size in the centre, and the background art continues, blurred, to both sides](docs/images/menu-triangle-3440x1440.jpg) | ![Mi'ihen Highroad at 5120 × 1440: the road and the hills on both sides stretch across a super-ultrawide screen](docs/images/miihen-5120x1440.jpg) |

*All screenshots were taken with the game's graphics at maximum. The wide ones show Widerscreen with its default
settings.*

## Requirements

- **The game.** FINAL FANTASY X / X-2 HD Remaster on Steam, build 25501027 — both **FINAL FANTASY X** and
  **FINAL FANTASY X-2** (including **Last Mission**). Widerscreen is made for that build of the game; another build
  may not work.
- **Fahrenheit 1.1.0** (or newer 1.1.x builds), the mod framework Widerscreen runs on, with the .NET 11 runtime it
  needs (its installation guide lists everything). This version of Widerscreen does not run on Fahrenheit
  1.0.0-alpha12; use Widerscreen 0.9.0 there (FFX only).
- **Windows or Linux.** Widerscreen has only been tested on Linux with Steam Proton. It has not been tested on
  native Windows yet. It should work there, and reports are welcome.

## Install

1. **Install Fahrenheit.** Download [Fahrenheit v1.1.0](https://github.com/fahrenheit-crew/fahrenheit/releases/tag/v1.1.0)
   and follow its [installation guide](https://github.com/fahrenheit-crew/fahrenheit/blob/main/docs/guides/guide-install.md).
2. **Add Widerscreen.** Download `xertrov.widerscreen.zip` from the
   [Widerscreen releases page](https://github.com/clankercode/ffx-widerscreen/releases). Start Fahrenheit's launcher
   (`fhstart`), choose **Mods > Install Mod** and pick the zip. By hand: the zip holds one folder,
   `xertrov.widerscreen`; copy it into the `mods` folder of your Fahrenheit installation.
3. **Turn it on, at the bottom of the list.** Tick **Enabled** for Widerscreen in the launcher's mod list, and keep it
   **below** your other mods there: the launcher loads its list from the bottom up, and Widerscreen should load first.
   The reason is in [Load order with other mods](#load-order-with-other-mods). If you start `fhstage0.exe` yourself
   instead of using the launcher, add a line `xertrov.widerscreen` near the **top** of `mods/loadorder`; the launcher
   rewrites that file each time you press Play.
4. **Start the game** through Fahrenheit and pick Borderless or Fullscreen on the game's Video settings page (or
   press Alt+Enter or F11 during play). Widerscreen then renders at your monitor's full size. In Windowed mode the game
   starts at its own Resolution, or at the last size you dragged the window to; maximize the window to use the
   whole screen.

To build it yourself instead, install the .NET 11 SDK, run `dotnet build Xertrov.Widerscreen.slnx -c Release` in a
copy of this repository, and copy `artifacts/deploy/rel/mods/xertrov.widerscreen` into `mods`.

## Settings

Press **F7** during play to open Fahrenheit's mod settings, then pick Widerscreen. The names below are the ones you
see there, and the code after each name is the setting's id. Fahrenheit pauses the game while the menu is open, so a
change shows when you close it. Settings marked *Restart* take effect at the next game start.

**Coming from Widerscreen 0.9.0?** Fahrenheit 1.1.0 stores settings under new names, so your old values are not read.
Set the ones you changed again, once.

| Setting | What it does | Default | Applies |
|---|---|---|---|
| **Mode** `mode` | Full applies everything on this page. Dependency-only changes nothing on screen and only serves other mods; the Video-page crash guard still runs. | Full | Restart |
| **Render width (0: auto)** `render.width` | The width the game renders at, in pixels (320 to 8192). 0 = automatic: Windowed starts at the game's own Resolution, or at the remembered window size; Borderless and Fullscreen start at the monitor's size. The arrows change it by 40; for any other size see [Exact render size](#exact-render-size). | 0 (automatic) | Restart |
| **Render height (0: auto)** `render.height` | The same, for the height. | 0 (automatic) | Restart |
| **Fix: resolution override** `fix.resolution` | Use the render width and height above as an exact size. With it off, Borderless and Fullscreen still use the monitor's size. | On | Restart |
| **3D aspect** `render.aspect` | Window: 3D scenes expand to the shape of the window. 16:9: the game's own behaviour, every scene in a 16:9 picture. Custom: scenes expand to a fixed aspect ratio, fitted into the window (the two custom settings are under Advanced). | Window | On closing the menu |
| **Fix: expanded 3D view** `fix.wide3d` | 3D scenes show more to the sides in wider windows, and more above and below in taller windows. Off: every scene is fitted to 16:9. | On | On closing the menu |
| **Fix: unstretched UI** `fix.ui` | In expanded 3D scenes the HUD, menus, text and minimap keep their 16:9 size and shape in a centred area, and damage numbers and cursors stay on their targets. Off: the interface is stretched to fill the expanded scene. | On | On closing the menu |
| **UI anchor** `ui.anchor` | Edges: HUD groups move toward the left or right edge, as far as the UI spread says. Centre: every group stays in the centred 16:9 area. | Edges | On closing the menu |
| **Automatic UI spread** `ui.spread.auto` | Widerscreen chooses how far the HUD groups move (see below). Off: the manual value under Advanced is used. | On | On closing the menu |
| **Fix: full-screen fills** `fix.fills` | In wide and tall scenes, the dimming behind menus and messages, the flashback filter and the Esc menu backdrop cover the whole window, and the background art of textured menus is filled in, blurred, beside the page. Needs the unstretched UI fix. | On | On closing the menu |
| **Fix: resizable window** `fix.resize` | Drag the window by its frame, or maximize it. Windowed mode only. | On | Restart |
| **Remember size** `fix.resize.remember` | Open the next window at the size you last dragged it to, or maximized if it was maximized. A change to the render width or height, or to the game's Resolution, clears the remembered size. | On | On closing the menu |
| **Alt+Enter / F11 mode** `fix.altenter` | Alt+Enter or F11 switches between windowed and your last borderless or fullscreen mode (borderless by default). Ignored during movies and while the Esc settings menu is open. | On | On closing the menu |
| **Fix: Video page crash** `fix.videopage` | Stops a crash in the game itself: at a resolution its Video page does not list, the game can close with error `0xC0000409` while the title loads. The page then shows the nearest listed size instead. On in every mode. | On | Restart |

With **Automatic UI spread** on (the default), the HUD groups move 75% of the way to the edges at 21:9 and ease to
50% at 32:9; tall windows follow their own curve.

The settings menu also lists settings whose names start with `Dev:`. They are test tools for the developers. Leave
them at their defaults.

<details>
<summary>Advanced settings</summary>

| Setting | What it does | Default | Applies |
|---|---|---|---|
| **Manual UI spread** `ui.spread` | How far the HUD moves toward the screen edges in wide scenes: 0 = everything in the centred 16:9 area, 1 = the battle commands and help at the left edge, the party list and turn order at the right, the minimap in its own corner. Used when Automatic UI spread is off. | 1 | On closing the menu |
| **Auto spread at 21:9** `ui.spread.21x9` | The spread the automatic setting uses at 21:9 sizes (2560 × 1080, 3440 × 1440) and narrower. | 0.75 | On closing the menu |
| **Auto spread at 32:9** `ui.spread.32x9` | The spread the automatic setting uses at 32:9 and wider. | 0.5 | On closing the menu |
| **Custom aspect width** `render.aspect_w` | The width part of the custom aspect ratio (21 for 21:9), used when 3D aspect is Custom. | 21 | On closing the menu |
| **Custom aspect height** `render.aspect_h` | The height part of the custom aspect ratio (9 for 21:9). | 9 | On closing the menu |
| **Show policy readout** `readout.imgui` | A line at the bottom left with the render size, the 16:9 box, and whether the current scene is expanded or shown as a 16:9 picture, and why. Not drawn in dependency-only mode. | Off | On closing the menu |
| **Log mode** `log.mode` | Quiet logs only the start and end of interactive window drags (keeping log files small). Verbose logs every resize step, post-process target resize, UI camera and anchor update. | Quiet | On closing the menu |

</details>

Fahrenheit saves the settings in `config/global/xertrov.widerscreen/Xertrov.Widerscreen.WiderscreenModule.json`
inside its installation folder.

### Exact render size

The arrows in the menu move the render width and height in steps of 40, which reaches the usual sizes (1920, 2560,
3440, 3840; 1080, 1440, 1600, 2160). For any other size, close the game, open the file above in a text editor and set
both numbers, for example 1366 × 768:

```json
"Xertrov.Widerscreen.WiderscreenModule.settings.render.width": 1366,
"Xertrov.Widerscreen.WiderscreenModule.settings.render.height": 768,
```

## Load order with other mods

Widerscreen works on its own. When two mods attach to the same game function, the order in `mods/loadorder`
matters. Fahrenheit runs the mod that comes later in the file first. A mod listed after Widerscreen therefore works
on the game's original 16:9 positions, and Widerscreen moves the result. A mod listed before Widerscreen gets
positions that Widerscreen has already moved. So Widerscreen should load before any other mod, and especially before
mods that change menus or text positions, or that build on Widerscreen.

Fahrenheit's launcher writes that file from its mod list, **bottom entry first**. In the launcher, keep Widerscreen at
the bottom of the list. In the file itself, which matters only if you start `fhstage0.exe` without the launcher, keep
it at the top.

If you use `ff33.control` together with the `yuta.fps-unlock` FPS unlock, this is the recommended order in the file (in the
launcher's list it runs from the bottom up):

```text
xertrov.widerscreen
yuta.ffx-mods
yuta.fps-unlock
ff33.control
```

Widerscreen changes a few values inside the running game: in FFX, the ones that hide damage numbers and enemy
Overdrive (limit) bars at the edges of the old 16:9 picture; and in both FFX and FFX-2, the strengths of the flashback
filter's layers. If another mod has changed one of them, Widerscreen leaves that value alone for the rest of the
session, and damage numbers and bars out in the added strips can then stay hidden. Do not combine Widerscreen with a
second mod that patches those values.

[docs/load-order.md](docs/load-order.md) has the details, including the parts of the game's code Widerscreen attaches
to.

## Known limits

- **Not every scene gets wider or taller.** Only real-time 3D scenes do: fields, battles and in-engine story
  scenes. Pre-rendered rooms, movies, the Sphere Grid and loading screens keep their 16:9 picture, with black bars
  around it.
- **Menus stay a 16:9 page in the middle.** The Esc menu, the main menu and the other menus keep the size and place
  they have at 16:9. With the default settings, the Esc menu's backdrop and the main menu's background art fill the
  rest of the screen. Message and choice windows, subtitles and Overdrive timers stay in the middle as well.
- **Fullscreen uses the primary monitor.** Borderless uses the monitor the game window is on. To play on a monitor
  that is not your primary one, start in Windowed mode, move the window to that monitor and press Alt+Enter or F11.
- **Switching straight from Fullscreen to Borderless can keep the old size** until the next mode switch. Switch
  to Windowed first, then to Borderless.
- **Dragging the window pauses the game on some desktops.** The picture always takes the new size when the drag
  ends. While you hold the mouse button, KDE Plasma on Wayland redraws live. Under Proton on an X11 desktop the
  game pauses until you let go (seen with Openbox; other X11 desktops probably behave the same). On native Windows
  the game is expected to pause too. On a Steam Deck you cannot drag a window's border at all.
- **The game's Video page shows a different resolution.** At a resolution the Video page does not list, it shows
  the nearest size it knows. Picking that size changes nothing; pick another size first if you want to switch.
- **Alt+Enter / F11 does nothing at some moments.** It is ignored during movies and loading screens, while the Esc
  settings menu is open, and when the window is minimized. Pressing it while blocked shows a brief message at the
  top of the screen explaining why.
- **Small things on 32:9 screens.** The blurred background beside the menu page looks softer than on 21:9. With a
  manual UI spread of 1, the bars on the blitzball player plates can run past the screen edge.

### Not tested yet

Please report anything you find in these cases (see [Reporting a bug](#reporting-a-bug)):

- Native Windows.
- GNOME and other X11 desktops besides Openbox, for the window drag.
- Plugging or unplugging monitors while the game runs, and a primary monitor that is not the leftmost or topmost
  one.
- Choosing menu entries with the mouse.
- Enemy Overdrive bars far out in the added side strips. They were only checked with a staged test, never in a
  normal battle.

## Reporting a bug

Please report bugs on GitHub: [clankercode/ffx-widerscreen/issues](https://github.com/clankercode/ffx-widerscreen/issues).
A clear report lets us reproduce the problem, so please include:

- **Your versions.** The Fahrenheit version and the Widerscreen version, and the other mods you have enabled.
- **Your setup.** Your monitor's resolution and aspect ratio, the screen mode you play in (windowed, borderless or
  fullscreen), and your system: Windows, or Linux with your desktop and Proton version.
- **Your settings.** Every Widerscreen setting you changed from the defaults.
- **The log file.** Each time the game starts, Fahrenheit writes a new folder, named by date and time, into the
  `logs` folder of its installation. Take the newest one and attach `Xertrov.Widerscreen.WiderscreenModule.log`
  from it. Its first line holds the Widerscreen version and your settings. If the game crashed, attach `core.log`
  from the same folder too: that is Fahrenheit's own log.
- **After a crash, the crash log.** Fahrenheit saves a crash log and a crash dump in the `crash` folder of its
  installation. This can take up to a minute, and the game may look frozen until it is done. Say in the report that
  you have them, but do not attach them to a public issue: they may contain personal information.
- **What happened.** A screenshot or short recording, the steps to reproduce it, and what you expected instead.

## For mod authors

Widerscreen publishes what it works out (the render size, where the 16:9 box is, whether the view is wide at the
moment, and events whenever that changes) and lets other mods take part: place an overlay where the HUD is, move a
UI group, keep a scene at 16:9, or hook and patch next to Widerscreen without stepping on its toes. The public API is
`Xertrov.Widerscreen.Api`. Its reference is [docs/api.md](docs/api.md), and every example in it comes from the
sample mod in [samples/](samples/README.md), which uses only the API and also runs when Widerscreen is not loaded.
[docs/load-order.md](docs/load-order.md) covers the load order and the game functions Widerscreen hooks.

## Licence

Widerscreen's own code is released into the public domain under [the Unlicense](LICENSE): use it, copy it or
change it for any purpose, without asking. Fahrenheit, which Widerscreen runs on, has its own licence: the
[GNU Lesser General Public License, version 3.0 or later](https://github.com/fahrenheit-crew/fahrenheit/blob/main/COPYING.LESSER).

## Credits

Widerscreen is made by XertroV and built on [Fahrenheit](https://github.com/fahrenheit-crew/fahrenheit),
© 2023–2026 The Fahrenheit contributors.

Widerscreen is a fan-made mod and is not affiliated with Square Enix.
