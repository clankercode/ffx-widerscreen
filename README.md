# xertrov.widerscreen

A Fahrenheit mod for FINAL FANTASY X HD Remaster (Steam) that renders at any resolution, widens 3D scenes (Hor+) and
keeps the UI at its 16:9 proportions, anchored to the screen edges instead of stretched.

Work in progress: not yet usable.

## UI anchoring (step 5)

In a wide 3D scene the HUD keeps its 16:9 size and moves toward the screen edges: battle commands and help left,
party list and turn order right, the minimap to its own corner, the blitzball HUD to the sides, the autosave icon to
the bottom right. `ui.spread.auto` (default on) picks how far from the picture's width (0.75 at 21:9, 0.5 at 32:9);
turn it off to set `ui.spread` yourself (0 to 1). Other mods can move groups through the layout API
(`IWiderscreenLayout`, API 1.2).
