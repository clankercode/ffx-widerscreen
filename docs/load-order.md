# Fahrenheit load order

Widerscreen can run by itself. Neither `ff33.control` nor `yuta.fps-unlock` is required. On Fahrenheit alpha12 for FFX Steam build 25501027, put the following entries in `mods/loadorder` if you use the ff33 FPS-unlock fork and `ff33.control` together:

```text
xertrov.widerscreen
yuta.ffx-mods
yuta.fps-unlock
ff33.control
```

Keep `yuta.ffx-mods` before `yuta.fps-unlock`. Keep Widerscreen before mods that consume its layout API, and keep `ff33.control` before its own consumers. The list above omits tools used only for testing.

## Battle damage numbers

Both Widerscreen and `ff33.control` hook the game's damage-number builder. With `ff33.control` **after** Widerscreen, its damage-number floor runs on the original 16:9 UI coordinates before Widerscreen temporarily shifts them to extend the cull bounds. That is the recommended order, especially at 4:3 or taller. The floor is still relative to the centred 16:9 UI band, not the whole client height.

The reverse order still draws the numbers, but on tall targets it can make an active floor too high. At 1440×1080, a popup that hits the floor can start about 135 px higher. This is an order-dependent offset, not a stretched number. Turning that floor off in `ff33.control` avoids it too.

## Switching display modes

Use the game's **Esc → System setting → Video** Screen Mode control, or **Alt+Enter** (`fix.altenter`, on by default) to toggle between Windowed and the last non-windowed mode (Borderless by default). The shortcut is inactive during movies and while the Esc settings menu is open.

In Full mode, Borderless stays on the monitor where the game window was, and returning to Windowed restores the previous position and size. A fresh start uses the primary monitor. Exclusive Fullscreen always uses the primary monitor because the game switches that display's mode. Startup and Screen Mode changes use the monitor's size unless `render.width` / `render.height` set an override. This does not change the game's saved Resolution. The resize frame and maximize button are only available in Windowed mode.
