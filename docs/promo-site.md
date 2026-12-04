# Promo site maintenance

`site/` publishes as-is through Pages on `main`. It has no production build step. For local checks, serve `site/` over HTTP and run `PLAYWRIGHT_MODULE=/path/to/playwright node tests/site/journey.cjs http://127.0.0.1:8000/`. Playwright is only a test dependency and Chromium must be installed. The test was written for the first design; it still exercises the native CSS timeline, the forced JS fallback, deep links and history, and focus, but its viewport and threshold assumptions predate the letterboxed stage below, so check it before relying on a failure.

## Layout

At aspect ≥1:1 (and height ≥500 CSS px, with motion allowed and JavaScript on) the page is a horizontal strip driven by vertical scroll (`journey.js`; CSS scroll-driven animations with a JS fallback). The coloured stage is never narrower than 21:9: when the window is less wide, the black bars above and below grow, and the mast and the chapter rail sit inside them (`--sh` is the stage height, `--u` one percent of it). Narrower than 1:1, reduced motion or no JavaScript: a plain vertical page. Every screenshot opens full screen on click (`zoom.js`: wheel and pinch to zoom, drag to pan). The Features panel has a square-window carousel (`carousel.js`).

## Image recipe

Images are native-resolution webp only (quality 92, method 6), one file per shot, converted from the PNG originals in `~/served-html/ff33/widerscreen/promo/originals/` (never commit the PNGs): `besaid` (5120×1440), `djose` and `macalania` and `event` (3440×1440), `miihen` (5120×1440), `djose-stock` (2560×1440), and the three 1440×1440 carousel shots `battle-1x1`, `overworld-1x1`, `blitz-1x1`. No JPEG or AVIF copies, no downsized variants: the zoom view shows the same file. The Open Graph PNG is independent of the in-page hero. The Djose stock shot must keep the wide shot's camera.

## Visual QA

Check each chapter at 16:9 (1920×1080), 21:9 (3440×1440), 32:9 (5120×1440), a square window (1280×1280) and a phone (390×844); check that fragment links (`#features`, `#battle`) land on their panel after load and after `location.hash` changes, that the carousel steps with its buttons and arrow keys, and that the zoom view opens, zooms, pans and closes. The images total about 8 MB; the first view loads only the hero.
