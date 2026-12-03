# Promo site maintenance

`site/` publishes as-is through Pages on `main`. It has no production build step. For local checks, serve `site/` over HTTP and run `PLAYWRIGHT_MODULE=/path/to/playwright node tests/site/journey.cjs http://127.0.0.1:8000/`. Playwright is only a test dependency and Chromium must be installed. The browser checks exercise the native CSS timeline, forced JS fallback, deep links and history, focus, and vertical layouts.

## Image recipe

Use the capture PNGs and labels from `~/served-html/ff33/widerscreen/promo/`, not `docs/images/` or the previous site's JPEGs. Keep the captures' original framing and do not commit the source PNGs. Generate 640 and 1280 from the 2560 original; use the corresponding native capture for 2560, 3440 and 5120. Mi’ihen uses its 5120 original at every width so the entire frame remains 32:9. The Djose stock frame has 640, 1280 and 1920 candidates. Strip metadata and resize with `magick input.png -strip -resize '<width>x>'`; the initial sets use AVIF quality 55 (`heic:speed=7`), WebP quality 81 (`webp:method=4`), and progressive JPEG quality 79 (4:2:0). Keep `imagesrcset` / `imagesizes` on the preload in sync with the Besaid AVIF source. The Open Graph PNG is independent of the in-page hero.

## Visual QA

The 2026-12-04 Chromium matrix captured all seven chapters at 390×844, 1440×900, 1920×1080, 2560×1080, 3440×1440, 5120×1440, and 1080×1440; also 1440×900 with reduced motion and with JavaScript disabled. An 11-frame sequence at 3440×1440 records the first transition. The visual review led to centering narrow landscape plates, aligning their headers, comparing stock first in the vertical layout, and delaying the Djose reveal until more of the stock frame is visible. Geometry checks cover the mast/rail clearance and no document overflow. At aspect ratios ≥2:1, windows below 900 CSS px tall stay vertical to keep the content clear of the fixed chrome.

At DPR 1 in headless Chromium, cold body bytes (assets plus HTML, without transfer headers) were about 415 kB on first view at 2560×1080, and 707 kB first / 1.58 MB after every chapter at 3440×1440. Besaid selected native-width AVIF at both 3440 and 5120. Three 9-second scroll sweeps at 3440×1440 sampled rAF intervals: CSS p50 16.7 ms, p95 16.7–16.8 ms, with one 166.7 ms outlier; forced JS fallback p50 16.7 ms, p95 16.7–16.8 ms. These are headless measurements, not an on-device end-to-end frame presentation guarantee.
