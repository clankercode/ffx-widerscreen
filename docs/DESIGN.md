# Widerscreen promo: a field guide projected at full width

**Mode: Banger.** For FFX players deciding whether to install, the page feels like a sequence of panoramic field plates: a broad sunlit opening becomes a camera demonstration, then play, the open road, a dark story beat and a calm technical landing.

## Structural studies

- **Projection track (selected):** immersive Besaid first, strong title in a contrast-controlled image corner, persistent chapter rail. Djose uses registered stock and wide plates to show the edges opening. Wide gameplay evidence stays complete, on separate sheets with their own labels. Harder to make offscreen keyboard focus predictable; that is an explicit browser gate.
- **Atlas with contact sheets:** text-led masthead, clickable thumbnail index, then a large side-by-side stock/mod pair. Skimming specs is easy, but visitors first see small crops; room geometry is hard to compare until a second interaction. Borrow its location and ratio indexing, not the thumbnail-led navigation.

## Contract

- Character: panoramic, field-noted, warm, direct. The signature is the camera widening at Djose, not a collection of effects. Progress follows native vertical scroll without snapping, smoothing, or wheel interception.
- Warm limestone body and amber action on a dark green-black canvas, derived from the daylight and shadows of the captures. One intentional dark theme: a projection surround and deliberate dark-to-light contrast with the unmodified photography. Images and captions sit on squared metal-like rules, not glass cards.
- System sans for interface and long-form copy, Georgia for display, monospace for numbered plates, ratio labels and install paths. Keep paragraphs to roughly 42–55 characters per line. Give gameplay UI its own unobscured image stage.
- Regular 21:9 captures stay whole in chapters; Besaid takes the entire opening panel. On 32:9 and wider, native 5120 captures are selected for the wide scenes. Mi’ihen is always shown in its original 32:9 framing, including at 16:9.
- Vertical is the base document. Motion requires JavaScript, no reduced-motion preference, width ≥1100 CSS px, height ≥700 CSS px, and aspect ≥3:2. At aspect ratios ≥2:1 the height floor rises to 900 CSS px. The height floor preserves the install/notes space; the width/aspect floor preserves the image and caption hierarchy. Short landscape windows and small/tall screens stay vertical.

| State | Composition | Interaction |
|---|---|---|
| Qualified desktop, JS + CSS timelines | Seven viewport-height panels in one sticky track | Native scroll; links/focus select a chapter |
| Qualified desktop, no CSS timeline | Same track and visible progress | Passive scroll, one requestAnimationFrame per update |
| Reduced motion / JS off / narrow / tall / short | Vertical, both Djose alternatives shown | Native links, tab order and scrolling |
| Deep link, skip, keyboard focus, browser history | Same document and headings | Keep target visible; never remove offscreen chapters from assistive technology |
| Slow or unavailable image | Reserved frame and descriptive alt | Install, links, and comparison explanation still readable |
