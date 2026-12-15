// Run against a static server for site/: PLAYWRIGHT_MODULE=/path/to/playwright node tests/site/journey.cjs URL
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { chromium } = require(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.argv[2] || 'http://127.0.0.1:18642/';
const ids = ['besaid', 'comparison', 'battle', 'superwide', 'story', 'features', 'install'];
const W = 1440; // strip width used by most scenarios

async function visiblePanel(page, id) {
  await page.waitForFunction(id => Math.abs(document.getElementById(id).getBoundingClientRect().left) < 2, id);
  assert.equal(await page.locator(`nav a[href="#${id}"][aria-current="location"]`).count(), 1);
}

// Scrolling has stopped (smooth wheel and key scrolls animate).
const atRest = page => page.waitForFunction(() => new Promise(resolve => {
  let last = scrollY, still = 0;
  const tick = () => { still = scrollY === last ? still + 1 : 0; last = scrollY; still > 12 ? resolve(true) : requestAnimationFrame(tick); };
  tick();
}), null, { timeout: 5000 });

const inView = (page, selector) => page.waitForFunction(selector => {
  const r = document.querySelector(selector).getBoundingClientRect();
  return r.top >= 0 && r.bottom <= innerHeight && r.left >= 0 && r.right <= innerWidth;
}, selector, { timeout: 5000 });

// Fully inside its panel's clip box and the viewport, and the top element at its centre (nothing covers it).
async function onScreen(page, selector) {
  assert.ok(await page.locator(selector).evaluate(el => {
    const r = el.getBoundingClientRect(), p = el.closest('.panel').getBoundingClientRect();
    const inPanel = r.width > 0 && r.top >= p.top && r.bottom <= p.bottom && r.left >= p.left && r.right <= p.right;
    const inView = r.top >= 0 && r.bottom <= innerHeight && r.left >= 0 && r.right <= innerWidth;
    const hit = document.elementFromPoint((r.left + r.right) / 2, (r.top + r.bottom) / 2);
    return inPanel && inView && (hit === el || el.contains(hit));
  }), `${selector} is fully on screen at ${page.viewportSize().width}x${page.viewportSize().height}`);
}

// Forces the JS fallback by hiding scroll-driven animations from CSS.supports.
const noTimeline = () => { const native = CSS.supports.bind(CSS); CSS.supports = (...args) => args[0] === 'animation-timeline' ? false : native(...args); };

// The page corrects a stray anchor-scroll rest only in the second after a fragment navigation (it reads
// performance.now()); the test moves that clock instead of waiting for it.
const fakeClock = () => {
  const real = performance.now.bind(performance);
  let skew = 0;
  performance.now = () => real() + skew;
  window.clock = ms => { skew += ms; };
};

(async () => {
  const browser = await chromium.launch();
  try {
    for (const fallback of [false, true]) {
      const open = async () => {
        const page = await browser.newPage({ viewport: { width: W, height: 900 } });
        if (fallback) await page.addInitScript(noTimeline);
        return page;
      };

      // Reading order, fragment links, focus and history.
      let page = await open();
      await page.goto(url);
      assert.deepEqual(await page.locator('main section[id]').evaluateAll(sections => sections.map(s => s.id)), ids, 'the seven chapters are in reading order');
      assert.equal(await page.locator('html').getAttribute('data-journey'), fallback ? 'js' : 'css');
      assert.equal(await page.locator('img:not([loading="lazy"])').count(), 1, 'only the hero is eager');
      await page.evaluate(() => scrollTo(0, document.documentElement.clientWidth * 2.5));
      await page.waitForFunction(() => Math.abs(document.getElementById('battle').getBoundingClientRect().left + document.documentElement.clientWidth / 2) < 2);
      await page.locator('nav a[href="#story"]').click();
      await visiblePanel(page, 'story');
      assert.equal(await page.evaluate(() => document.activeElement.id), 'story-title');
      await page.goBack();
      await page.waitForFunction(() => Math.abs(scrollY - document.documentElement.clientWidth * 2.5) < 2);
      await page.goForward();
      await visiblePanel(page, 'story');
      await page.close();

      // A fresh deep link (a real navigation). Scrolling right or left moves the strip exactly as scrolling down or
      // up does, with a fragment in the URL and in single steps: a rest near the top of the strip is the reader's,
      // not an anchor-scroll leftover.
      page = await open();
      await page.goto(`${url}#install`);
      await visiblePanel(page, 'install');
      await page.keyboard.press('Home');
      await visiblePanel(page, 'besaid');
      await page.waitForFunction(() => scrollY === 0, null, { timeout: 5000 });
      await page.mouse.move(720, 450);
      const press = async key => {
        const from = await page.evaluate(() => scrollY);
        await page.keyboard.press(key);
        await page.waitForFunction(from => Math.abs(scrollY - from) > 8, from, { timeout: 5000 });
        await atRest(page);
        return (await page.evaluate(() => scrollY)) - from;
      };
      const down = await press('ArrowDown');
      assert.ok(down > 8, 'ArrowDown moves the strip');
      assert.equal(await press('ArrowRight'), down, 'ArrowRight moves the strip like ArrowDown');
      await page.mouse.wheel(0, 60);
      await page.waitForFunction(y => Math.abs(scrollY - y) < 1, 2 * down + 60, { timeout: 5000 });
      await page.mouse.wheel(60, 0);
      await page.waitForFunction(y => Math.abs(scrollY - y) < 1, 2 * down + 120, { timeout: 5000 });
      await page.mouse.wheel(0, 800);
      await page.waitForFunction(y => Math.abs(scrollY - y) < 1, 2 * down + 920, { timeout: 5000 });
      await page.mouse.wheel(800, 0);
      await page.waitForFunction(y => Math.abs(scrollY - y) < 1, 2 * down + 1720, { timeout: 5000 });
      await page.mouse.wheel(-800, 0);
      await page.waitForFunction(y => Math.abs(scrollY - y) < 1, 2 * down + 920, { timeout: 5000 });
      // Shift+wheel is a horizontal wheel (Chromium reports it as a vertical one with the modifier), and sub-pixel
      // deltas add up instead of being rounded away.
      await page.keyboard.down('Shift');
      await page.mouse.wheel(0, 250);
      await page.keyboard.up('Shift');
      await page.waitForFunction(y => Math.abs(scrollY - y) < 1, 2 * down + 1170, { timeout: 5000 });
      await page.evaluate(() => {
        for (let i = 0; i < 100; i++) document.querySelector('.hero img').dispatchEvent(new WheelEvent('wheel', { deltaX: .4, bubbles: true, cancelable: true }));
      });
      await page.waitForFunction(y => Math.abs(scrollY - y) < 1, 2 * down + 1210, { timeout: 5000 });
      await page.close();

      // The anchor-scroll guard: a stray rest (the strip's own layout offset) is corrected in the second after a
      // fragment navigation, and left alone after it.
      page = await open();
      await page.addInitScript(fakeClock);
      await page.goto(`${url}?guard#features`);
      await visiblePanel(page, 'features');
      await page.waitForLoadState('load');
      await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
      await page.evaluate(() => { clock(-60000); scrollTo(0, document.querySelector('.track').offsetTop); });
      await page.waitForFunction(W => scrollY === 5 * W, W, { timeout: 5000 });
      await page.evaluate(() => { clock(120000); scrollTo(0, document.querySelector('.track').offsetTop); });
      await atRest(page);
      assert.equal(await page.evaluate(() => scrollY), await page.evaluate(() => document.querySelector('.track').offsetTop), 'a rest near the top after the navigation window is left alone');
      await page.close();

      // A reader who scrolls before the page has finished loading keeps their place when it does.
      page = await open();
      let release;
      const held = new Promise(resolve => { release = resolve; });
      await page.route('**/img/besaid.webp', async route => { await held; await route.continue(); });
      await page.goto(`${url}#install`, { waitUntil: 'domcontentloaded' });
      await page.mouse.move(720, 450);
      await page.keyboard.press('Home');
      await page.waitForFunction(() => scrollY === 0, null, { timeout: 5000 });
      await page.keyboard.press('ArrowRight');
      await page.waitForFunction(() => scrollY > 8, null, { timeout: 5000 });
      await atRest(page);
      release();
      await page.waitForLoadState('load');
      await page.waitForTimeout(300);
      await atRest(page);
      assert.ok(await page.evaluate(() => scrollY > 8 && scrollY < 100), 'input given before load is not overridden by the fragment landing');
      await page.close();

      // The carousel keeps a horizontal wheel over it: over the slides, at their end stops, and over its buttons.
      page = await open();
      await page.goto(`${url}#features`);
      await visiblePanel(page, 'features');
      await page.locator('#features .slides').hover();
      await page.mouse.wheel(-200, 0);
      await atRest(page);
      assert.equal(await page.evaluate(() => scrollY), 5 * W, 'a horizontal wheel past the carousel\'s first slide does not move the strip');
      await page.mouse.wheel(400, 0);
      await page.waitForFunction(() => document.querySelector('#features .slides').scrollLeft > 0, null, { timeout: 5000 });
      await page.mouse.wheel(400, 0);
      await page.waitForFunction(() => { const slides = document.querySelector('#features .slides'); return slides.scrollLeft >= slides.scrollWidth - slides.clientWidth - 1; }, null, { timeout: 5000 });
      await page.mouse.wheel(200, 0);
      await atRest(page);
      assert.equal(await page.evaluate(() => scrollY), 5 * W, 'a horizontal wheel past the carousel\'s last slide does not move the strip');
      await page.locator('#features .car-prev').hover();
      await page.mouse.wheel(-200, 0);
      await atRest(page);
      assert.equal(await page.evaluate(() => scrollY), 5 * W, 'a horizontal wheel over a carousel button does not move the strip');
      await page.close();

      // Back returns to where the reader was, not to the fragment's panel.
      page = await open();
      await page.addInitScript(fakeClock);
      await page.goto(`${url}#features`);
      await visiblePanel(page, 'features');
      await page.evaluate(() => { clock(120000); scrollTo(0, 100); });
      await atRest(page);
      await page.locator('.chapter-rail a[href="#install"]').click();
      await page.waitForFunction(W => scrollY === 6 * W, W, { timeout: 5000 });
      await page.goBack();
      await atRest(page);
      assert.equal(await page.evaluate(() => scrollY), 100, 'Back restores a saved position near the top of the strip');
      await page.close();

      // After a switch to the vertical page, Back and Forward still move between the sections.
      page = await open();
      await page.goto(url);
      await page.locator('.chapter-rail a[href="#story"]').click();
      await visiblePanel(page, 'story');
      await page.locator('.chapter-rail a[href="#install"]').click();
      await visiblePanel(page, 'install');
      await page.setViewportSize({ width: 799, height: 650 });
      await page.waitForFunction(() => !document.documentElement.hasAttribute('data-journey'));
      await page.goBack();
      await inView(page, '#story-title');
      await page.goForward();
      await inView(page, '#install-title');
      await page.close();

      // A focused action stays visible when the strip turns into the vertical page.
      page = await open();
      await page.goto(url);
      await page.evaluate(() => document.querySelector('#install .button').focus());
      await visiblePanel(page, 'install');
      await page.setViewportSize({ width: 1080, height: 1440 });
      await page.waitForFunction(() => !document.documentElement.hasAttribute('data-journey'));
      await inView(page, '#install .button');
      await page.close();
    }

    for (const [width, height, javaScriptEnabled, reducedMotion] of [[390,844,true,'no-preference'], [1080,1440,true,'no-preference'], [500,500,true,'no-preference'], [799,600,true,'no-preference'], [1440,480,true,'no-preference'], [1440,900,true,'reduce'], [1440,900,false,'no-preference']]) {
      const page = await browser.newPage({ viewport: { width, height }, javaScriptEnabled, reducedMotion });
      await page.goto(url);
      assert.equal(await page.locator('html').getAttribute('data-journey'), null);
      assert.ok(await page.locator('#comparison').evaluate(el => el.getBoundingClientRect().top > 0));
      assert.ok(await page.locator('.stock img').isVisible());
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth));
      await page.locator('.mast a[href="#install"]').click();
      assert.equal(new URL(page.url()).hash, '#install');
      assert.ok(await page.locator('#install h2').evaluate(el => el.getBoundingClientRect().top < innerHeight && el.getBoundingClientRect().bottom > 0));
      await page.close();
    }
    // The strip starts at 800px wide; below that the page is vertical.
    for (const [width, height] of [[799,600], [720,600], [500,500]]) {
      const page = await browser.newPage({ viewport: { width, height } });
      await page.goto(url);
      assert.equal(await page.locator('html').getAttribute('data-journey'), null, `${width}x${height} stays vertical`);
      await page.close();
    }
    // Wide and short: the stage is clipped, so the download action has to fit on its panel at every size.
    for (const [width, height] of [[1920,1080], [800,500], [800,800], [1024,768], [2154,1022], [3430,1022], [2560,700], [1920,600], [1920,500], [5120,1440]]) {
      const page = await browser.newPage({ viewport: { width, height } });
      await page.goto(url);
      assert.notEqual(await page.locator('html').getAttribute('data-journey'), null);
      assert.equal(await page.locator('.scroll-hint').textContent(), 'Scroll to explore (↓ or →)');
      await onScreen(page, '#besaid .button');
      await onScreen(page, '#besaid .hero-next');
      await page.locator('.mast-install').click();
      await visiblePanel(page, 'install');
      await onScreen(page, '#install .button');
      await page.close();
    }
    // Widening from the vertical page starts the strip on the panel that is on screen at the new size, not on the first.
    {
      const narrow = await browser.newPage({ viewport: { width: 799, height: 900 } });
      await narrow.goto(url);
      await narrow.evaluate(() => document.getElementById('battle').scrollIntoView());
      const y = await narrow.evaluate(() => scrollY);
      const reference = await browser.newPage({ viewport: { width: 1920, height: 1080 }, reducedMotion: 'reduce' });
      await reference.goto(url);
      const expected = await reference.evaluate(y => { scrollTo(0, y); return [...document.querySelectorAll('.track > .panel')].findIndex(panel => panel.getBoundingClientRect().bottom > 0); }, y);
      await reference.close();
      assert.ok(expected > 0, 'the reference page is scrolled past the first panel');
      await narrow.setViewportSize({ width: 1920, height: 1080 });
      await narrow.waitForFunction(() => document.documentElement.hasAttribute('data-journey'));
      assert.equal(await narrow.evaluate(() => scrollY), expected * 1920, 'the strip starts on the panel that was on screen');
      await narrow.close();
    }
    // Touch: a horizontal drag moves the strip, a vertical one still scrolls it natively, the carousel keeps its own.
    const touch = await browser.newContext({ viewport: { width: 1024, height: 768 }, hasTouch: true });
    const page = await touch.newPage();
    const cdp = await touch.newCDPSession(page);
    const points = frames => frames.map(([x, y], i) => ({ x, y, id: i + 1 }));
    const drag = async (from, to) => {
      const at = i => [from[0] + (to[0] - from[0]) * i / 12, from[1] + (to[1] - from[1]) * i / 12];
      await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: points([at(0)]) });
      for (let i = 1; i <= 12; i++) await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: points([at(i)]) });
      await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
    };
    const gesture = async frames => {
      await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: points(frames[0]) });
      for (const frame of frames.slice(1)) await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: points(frame) });
      await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
    };
    // A third of a second without movement: a touch scroll still in motion would swallow the next jump.
    const settled = () => page.waitForFunction(() => new Promise(resolve => {
      let last = scrollY, still = 0;
      const tick = () => { still = scrollY === last ? still + 1 : 0; last = scrollY; still > 20 ? resolve(true) : requestAnimationFrame(tick); };
      tick();
    }), null, { timeout: 5000 });
    await page.goto(url);
    await drag([700, 400], [400, 400]);
    await page.waitForFunction(() => Math.abs(scrollY - 300) < 1, null, { timeout: 5000 });
    await drag([400, 300], [400, 500]);
    await page.waitForFunction(() => scrollY < 250, null, { timeout: 5000 });
    await settled();
    await page.locator('.chapter-rail a[href="#features"]').click();
    await visiblePanel(page, 'features');
    const slides = await page.locator('#features .slides').boundingBox();
    const y = await page.evaluate(() => scrollY);
    await drag([slides.x + slides.width * .7, slides.y + slides.height / 2], [slides.x + slides.width * .3, slides.y + slides.height / 2]);
    await page.waitForFunction(() => document.querySelector('#features .slides').scrollLeft > 0, null, { timeout: 5000 });
    assert.equal(await page.evaluate(() => scrollY), y, 'a horizontal drag over the carousel does not move the strip');
    // A short swipe over a screenshot moves the strip and does not open it.
    await page.evaluate(() => scrollTo(0, 2 * 1024));
    await settled();
    const shot = await page.locator('#battle picture[data-zoom]').boundingBox();
    const cx = shot.x + shot.width / 2, cy = shot.y + shot.height / 2;
    await gesture([[[cx, cy]], ...[1, 2, 3, 4, 5, 6].map(i => [[cx - i * 2, cy]])]);
    await page.waitForTimeout(300);
    assert.equal(await page.evaluate(() => scrollY), 2 * 1024 + 12, 'a 12px swipe moves the strip');
    assert.equal(await page.locator('.lightbox').count(), 0, 'a swipe over a screenshot does not open it');
    // A mostly vertical drag is the browser's: the strip is never nudged the other way before the browser takes over.
    await page.evaluate(() => scrollTo(0, 400));
    await settled();
    await gesture([[[600, 300]], [[590, 330]], [[580, 360]]]);
    await settled();
    assert.ok(await page.evaluate(() => scrollY <= 400), 'a mostly vertical drag never moves the strip the wrong way');
    await page.evaluate(() => scrollTo(0, 400));
    await settled();
    await gesture([[[400, 300], [600, 300]], [[380, 300], [620, 300]], [[360, 300], [640, 300]]]);
    await settled();
    assert.equal(await page.evaluate(() => scrollY), 400, 'a pinch does not move the strip');
    await touch.close();

    // A reader's large default font: the strip would clip the download action, so the page is vertical. The headless
    // shell ignores the preference, so this needs Playwright's full Chromium build.
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'journey-font-'));
    fs.mkdirSync(path.join(dir, 'Default'), { recursive: true });
    fs.writeFileSync(path.join(dir, 'Default', 'Preferences'), JSON.stringify({ webkit: { webprefs: { default_font_size: 32 } } }));
    let large;
    try {
      large = await chromium.launchPersistentContext(dir, { channel: 'chromium', viewport: { width: 1920, height: 500 } });
    } catch {
      console.log('skipped the large-font scenario: no full Chromium build for this Playwright');
    }
    if (large) {
      for (const [width, height] of [[1920, 500], [1024, 768], [1920, 1080]]) {
        const big = await large.newPage();
        await big.setViewportSize({ width, height });
        await big.goto(url);
        assert.equal(await big.locator('html').getAttribute('data-journey'), null, `a 32px default font at ${width}x${height} stays vertical`);
        assert.equal(await big.evaluate(() => getComputedStyle(document.documentElement).fontSize), '32px', 'the reader\'s text size is kept');
        assert.ok(await big.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth));
        for (const selector of ['#besaid .button', '#install .button']) {
          assert.ok(await big.locator(selector).evaluate(el => {
            el.scrollIntoView({ block: 'center' });
            const r = el.getBoundingClientRect();
            return r.top >= 0 && r.bottom <= innerHeight && r.left >= 0 && r.right <= innerWidth;
          }), `${selector} is reachable at ${width}x${height} with a 32px default font`);
        }
        await big.close();
      }
      await large.close();
      fs.rmSync(dir, { recursive: true, force: true });
    }
    console.log('browser scenarios passed (CSS, JS fallback, horizontal wheel and keys, deep links, history, phone, portrait, short, reduced motion, JS off, wide and short, touch, large font).');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
