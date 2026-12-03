// Run against a static server for site/: PLAYWRIGHT_MODULE=/path/to/playwright node tests/site/journey.cjs URL
const assert = require('node:assert/strict');
const { chromium } = require(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.argv[2] || 'http://127.0.0.1:18642/';
const ids = ['besaid', 'comparison', 'battle', 'superwide', 'story', 'features', 'install'];

async function visiblePanel(page, id) {
  await page.waitForFunction(id => Math.abs(document.getElementById(id).getBoundingClientRect().left) < 2, id);
  assert.equal(await page.locator(`nav a[href="#${id}"][aria-current="location"]`).count(), 1);
}

(async () => {
  const browser = await chromium.launch();
  try {
    for (const fallback of [false, true]) {
      const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
      if (fallback) await page.addInitScript(() => { const native = CSS.supports.bind(CSS); CSS.supports = (...args) => args[0] === 'animation-timeline' ? false : native(...args); });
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
      await page.goto(`${url}#install`);
      await visiblePanel(page, 'install');
      await page.keyboard.press('Home');
      await visiblePanel(page, 'besaid');
      await page.evaluate(() => document.querySelector('#install .button').focus());
      await visiblePanel(page, 'install');
      await page.setViewportSize({ width: 1080, height: 1440 });
      await page.waitForFunction(() => !document.documentElement.hasAttribute('data-journey'));
      assert.ok(await page.locator('#install .button').evaluate(el => {
        const rect = el.getBoundingClientRect();
        return rect.top >= 0 && rect.bottom <= innerHeight;
      }), 'the focused install action stays visible when turning vertical');
      await page.close();
    }
    for (const [width, height, javaScriptEnabled, reducedMotion] of [[390,844,true,'no-preference'], [1080,1440,true,'no-preference'], [1440,650,true,'no-preference'], [1440,900,true,'reduce'], [1440,900,false,'no-preference']]) {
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
    for (const width of [2560, 5120]) {
      const page = await browser.newPage({ viewport: { width, height: 700 } });
      await page.goto(url);
      assert.equal(await page.locator('html').getAttribute('data-journey'), null, `short ultrawide at ${width}px stays vertical`);
      await page.locator('.mast-install').click();
      assert.ok(await page.locator('#install .button').isVisible());
      await page.close();
    }
    console.log('9 browser scenarios passed (CSS, JS fallback, phone, portrait, short, reduced motion, JS off).');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
