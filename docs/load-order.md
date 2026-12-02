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

The reverse order still draws the numbers, but on tall targets it can make an active floor too high. At 1440×1080, a popup that hits the floor can start about 135 px higher. This is an order-dependent offset, not a stretched number. As an alternative, set `ff33.control`’s **Damage numbers: top floor (%)** to `0` in F7 to turn the floor off.

The ff33 chat overlay's automatic dim-under-popup feature is separate. It still maps its glyph snapshot over the whole display, not Widerscreen's 16:9 UI band. Its overlap estimates can be wrong even in the recommended order, particularly outside the band. Neither order guarantees accurate chat dimming there.

## Switching display modes

Use the game's **Esc → System setting → Video** screen-mode control. FFX disables DXGI's Alt+Enter shortcut; Widerscreen does not bind its own. The resize frame and maximize button are for windowed mode only. The fullscreen and borderless game modes use their own undecorated windows.
