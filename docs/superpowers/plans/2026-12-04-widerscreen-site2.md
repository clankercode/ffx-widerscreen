# Widerscreen site v2 implementation plan

> **For agentic workers:** Execute directly for this no-subagents lane; use the checkboxes and browser gates below.

**Goal:** Make the promo page itself demonstrate how Widerscreen opens Spira.
**Architecture:** Vertical HTML baseline, progressively enhanced sticky horizontal chapters; CSS root scroll timelines, with an rAF fallback. Responsive encoded captures are checked into `site/img/` and require no deployment build.
**Stack:** HTML/CSS/vanilla JS, ImageMagick offline, Playwright for verification.
**Spec:** [Design contract](../../DESIGN.md); operator brief `brief-site2.md`.

- [x] Write browser assertions for chapter positions, first-view load, deep links, focus/history, CSS fallback and vertical layouts. See the baseline fail the missing journey assertion.
- [x] Build `site/index.html`, `site/style.css`, and `site/journey.js`; verify the same tests pass against the actual static route.
- [x] Encode responsive captures from the manifest originals; inspect native candidate choice, first-view and page transfer weights, and validate media/link integrity.
- [x] Inspect the seven requested viewport sets and both motion opt-outs, then recapture the final revision. Record scroll motion and frame times at 3440×1440. Publish the site and generated evidence gallery; commit explicit lane paths only.
