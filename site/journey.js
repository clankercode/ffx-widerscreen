(() => {
  const root = document.documentElement;
  const track = document.querySelector('.track');
  const stage = document.querySelector('.stage');
  const panels = [...track.children];
  const links = [...document.querySelectorAll('.chapter-rail a')];
  // The strip needs 800px: below that its three-column Features and Install panels are taller than the stage and
  // the clipped copy hides the download action, so the page stays vertical.
  const eligible = matchMedia('(prefers-reduced-motion: no-preference) and (min-width: 800px) and (min-aspect-ratio: 1/1) and (min-height: 500px)');
  const nativeTimeline = CSS.supports('animation-timeline', 'scroll(root block)') && CSS.supports('animation-range', '4% 16%');
  const clamp = (value, max = 1) => Math.max(0, Math.min(value, max));
  let width = 0;
  let travel = 0;
  let active = -1;
  let pending = 0;
  let navigating = false;
  let anchorWindow = 0;
  let anchorLive = false; // no reader input since the last fragment navigation
  let anchorTarget = null; // where a stray anchor scroll goes when it is not the fragment's panel
  let size = ''; // viewport size the strip layout was last checked at

  function update() {
    pending = 0;
    if (!width) return;
    const y = clamp(window.scrollY, travel);
    const index = Math.round(y / width);
    if (index !== active) {
      links[active]?.removeAttribute('aria-current');
      links[index].setAttribute('aria-current', 'location');
      active = index;
    }
    if (nativeTimeline) return;
    const progress = y / travel;
    stage.style.setProperty('--shift', `${-y}px`);
    stage.style.setProperty('--progress', progress);
    panels[0].style.setProperty('--drift', `${clamp(y / width) * width * .09}px`);
    panels[1].style.setProperty('--closed', 1 - clamp((progress - .115) / (1 / 6 - .115)));
    panels[1].style.setProperty('--stock-opacity', 1 - clamp((progress - .12) / (1 / 6 - .12)));
    // Write only for the two panels that can currently be on screen.
    for (let i = Math.floor(y / width); i <= Math.ceil(y / width); i++) {
      if (!i) continue;
      const start = parseFloat(panels[i].style.getPropertyValue('--entry')) / 100;
      const fade = clamp((progress - start) / (i / (panels.length - 1) - start));
      panels[i].style.setProperty('--entry-offset', `${(1 - fade) * 2.25}rem`);
      panels[i].style.setProperty('--entry-opacity', .78 + fade * .22);
    }
  }

  function schedule() {
    if (width && !pending) pending = requestAnimationFrame(update);
  }

  function destination(hash = location.hash) {
    // IDs on this static page are ASCII; an unrelated or malformed fragment is left to the browser.
    const target = document.getElementById(hash.slice(1));
    const panel = target?.closest('.panel');
    return panel ? { panel, index: panels.indexOf(panel) } : null;
  }

  function land(index) {
    window.scrollTo({ top: index * width, left: 0, behavior: 'instant' });
    schedule();
  }

  // The reader's default text size and the unscaled stage, measured the way the stylesheet computes them: below
  // 540px of stage the root size shrinks with it, to three quarters at most.
  const probe = document.createElement('div');
  probe.style.cssText = 'position:fixed;visibility:hidden;height:100vh;width:42.857vw;font-size:medium';
  function fitScale() {
    root.append(probe);
    const { width: wide, height: tall } = probe.getBoundingClientRect();
    const reader = parseFloat(getComputedStyle(probe).fontSize);
    probe.remove();
    return Math.max(.75, Math.min(1, Math.min(tall - 9 * reader, wide) / 540));
  }

  // The strip clips its panels, so it may only run while every panel's content fits the stage height at the
  // reader's text size. When it does not (a large default font, a zoomed page), the page is vertical, where
  // nothing is hidden.
  function fits() {
    if (!panels.every(panel => panel.scrollHeight <= panel.clientHeight + 1)) return false;
    // A panel can also overflow at its top alone, which scrollHeight does not report: check the download actions.
    return [...track.querySelectorAll('.button')].every(button => {
      const r = button.getBoundingClientRect(), p = button.closest('.panel').getBoundingClientRect();
      return r.top >= p.top - 1 && r.bottom <= p.bottom + 1;
    });
  }

  function goVertical(focused, position) {
    root.removeAttribute('data-journey');
    width = travel = 0;
    size = '';
    links[active]?.removeAttribute('aria-current');
    active = -1;
    if (position !== null) (focused || panels[Math.round(position)]).scrollIntoView({ block: 'start', behavior: 'instant' });
  }

  function refresh() {
    const oldWidth = width;
    const position = oldWidth ? clamp(window.scrollY / oldWidth, panels.length - 1) : null;
    const focused = document.activeElement.closest('.panel');
    // The panel on screen in the layout being left (in the strip every panel shares a top edge).
    const visible = panels.findIndex(panel => panel.getBoundingClientRect().bottom > 0);
    if (!eligible.matches) {
      if (oldWidth) goVertical(focused, position);
      return;
    }
    // The sticky viewport is the source of truth, including non-overlay scrollbars.
    const nextWidth = stage.clientWidth;
    // The layout depends on the height as well, so a height-only resize is checked again.
    const nextSize = oldWidth ? `${nextWidth}x${stage.clientHeight}` : '';
    if (nextSize && nextSize === size) return;
    width = nextWidth;
    travel = width * (panels.length - 1);
    root.style.setProperty('--panel-width', `${width}px`);
    root.style.setProperty('--travel', `${travel}px`);
    root.dataset.journey = nativeTimeline ? 'css' : 'js';
    root.style.setProperty('--fit', fitScale());
    if (!fits()) {
      goVertical(focused, position);
      return;
    }
    size = `${width}x${stage.clientHeight}`;
    if (!oldWidth) {
      history.scrollRestoration = 'manual';
      if (destination()) anchoring();
    }
    land(position ?? destination()?.index ?? Math.max(0, visible));
  }

  // Left/right input drives the same vertical scroll as up/down: a horizontal wheel or trackpad swipe, a
  // horizontal touch drag and the arrow keys.
  function inSideScroller(target) {
    // A horizontally scrollable ancestor keeps every horizontal gesture, at its end stops too; so does the carousel
    // as a whole, its arrow buttons included (they sit over the slides' edges, where a drag would start).
    if (target.closest?.('.carousel')) return true;
    for (let el = target; el && el !== document.body; el = el.parentElement) {
      if (el.scrollWidth > el.clientWidth && /^(auto|scroll)$/.test(getComputedStyle(el).overflowX)) return true;
    }
    return false;
  }

  let wheelRest = 0; // sub-pixel wheel input, which the browser would round away event by event
  window.addEventListener('wheel', event => {
    if (!width || event.defaultPrevented || event.ctrlKey) return;
    // Chromium reports Shift+wheel as a vertical wheel with the modifier; other browsers already turn it into deltaX.
    const shifted = event.shiftKey && !event.deltaX;
    if (!shifted && Math.abs(event.deltaX) <= Math.abs(event.deltaY)) return;
    const delta = shifted ? event.deltaY : event.deltaX;
    if (inSideScroller(event.target)) return;
    event.preventDefault();
    // Pixels, lines (Firefox) or pages.
    wheelRest += delta * (event.deltaMode === 1 ? 40 : event.deltaMode === 2 ? window.innerHeight : 1);
    const whole = Math.trunc(wheelRest);
    if (whole) {
      wheelRest -= whole;
      window.scrollBy(0, whole);
    }
  }, { passive: false });

  // A touch drag moves the strip once it is clearly horizontal; a vertical drag or a second finger is the browser's.
  const SLOP = 8;
  const touches = new Set();
  let swipe = null;
  let swallowed = false; // a swipe that moved the strip ended on something that would otherwise get the click
  window.addEventListener('pointerdown', event => {
    if (event.pointerType !== 'touch') return;
    // The first touch of a new gesture; any pointer left over from an earlier one is stale.
    if (event.isPrimary) touches.clear();
    touches.add(event.pointerId);
    swipe = touches.size === 1 && width && stage.contains(event.target) ? { id: event.pointerId, x: event.clientX, y: event.clientY, locked: false } : null;
  }, { capture: true });
  stage.addEventListener('pointermove', event => {
    if (!swipe || event.pointerId !== swipe.id) return;
    const dx = event.clientX - swipe.x, dy = event.clientY - swipe.y;
    if (!swipe.locked) {
      if (Math.abs(dx) < SLOP && Math.abs(dy) < SLOP) return;
      if (Math.abs(dy) >= Math.abs(dx) || inSideScroller(event.target)) {
        swipe = null;
        return;
      }
      swipe.locked = true;
      swallowed = true;
    }
    swipe.x = event.clientX;
    swipe.y = event.clientY;
    window.scrollBy(0, -dx);
  });
  for (const type of ['pointerup', 'pointercancel']) {
    window.addEventListener(type, event => {
      touches.delete(event.pointerId);
      if (swipe?.id === event.pointerId) swipe = null;
    }, { capture: true });
  }

  window.addEventListener('click', event => {
    if (!swallowed) return;
    swallowed = false;
    event.preventDefault();
    event.stopPropagation();
  }, { capture: true });

  window.addEventListener('keydown', event => {
    if (!width || event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') return;
    if (event.target.closest?.('.carousel, .lightbox')) return;
    // The same step the browser takes for ArrowUp and ArrowDown.
    event.preventDefault();
    window.scrollBy(0, (event.key === 'ArrowRight' ? 1 : -1) * 40);
  });

  document.addEventListener('click', event => {
    const link = event.target.closest('a[href^="#"]');
    if (!width || !link || event.defaultPrevented || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || event.button !== 0) return;
    const hash = link.getAttribute('href');
    const dest = destination(hash);
    if (!dest) return;
    event.preventDefault();
    if (hash !== location.hash) {
      history.replaceState({ journeyY: window.scrollY / width }, '');
      history.pushState({ journeyY: dest.index }, '', hash);
    }
    land(dest.index);
    navigating = true;
    dest.panel.querySelector('h1, h2').focus({ preventScroll: true });
    navigating = false;
  });

  // A fragment navigation can leave the browser's own anchor scroll (the strip's layout offset, not a panel) as the
  // resting position. It arrives within moments of the navigation and before any input from the reader, so a stray
  // rest is corrected only in the second after a navigation and only until the reader gives input; a reader's own
  // small scroll near the top of the strip is left alone.
  const guarding = () => anchorLive && performance.now() < anchorWindow;
  function anchoring(target = null) {
    anchorLive = true;
    anchorWindow = performance.now() + 1000;
    anchorTarget = target;
  }
  for (const type of ['wheel', 'keydown', 'pointerdown', 'touchstart']) {
    window.addEventListener(type, () => {
      anchorLive = false;
      anchorWindow = 0;
      swallowed = false;
    }, { capture: true, passive: true });
  }

  window.addEventListener('popstate', event => {
    const saved = event.state?.journeyY;
    if (!width) {
      // Vertical page: the browser cannot know where in the strip a saved entry was, so go to the section it names.
      (destination()?.panel ?? (saved != null ? panels[Math.round(saved)] : null))?.scrollIntoView({ block: 'start', behavior: 'instant' });
      return;
    }
    // A restored position is the reader's own: a stray anchor scroll goes back there, not to the fragment's panel.
    anchoring(saved ?? null);
    land(saved ?? destination()?.index ?? 0);
  });
  window.addEventListener('hashchange', () => {
    if (!width || history.state?.journeyY != null) return;
    anchoring();
    // The browser scrolls to the fragment's layout position (the strip's top offset, not a panel) around this
    // event, so land now and again after it has settled.
    const index = destination()?.index ?? 0;
    land(index);
    requestAnimationFrame(() => requestAnimationFrame(() => { if (anchorLive) land(index); }));
  });
  window.addEventListener('scrollend', () => {
    // A resting position between panels at the top of the strip (for example y=141) right after a fragment
    // navigation is an anchor-scroll leftover.
    if (width && guarding() && window.scrollY % width && window.scrollY < width / 2 && location.hash) land(anchorTarget ?? destination()?.index ?? 0);
  });
  window.addEventListener('focusin', event => {
    if (!width || navigating) return;
    const panel = event.target.closest('.panel');
    if (!panel) return;
    // overflow: clip prevents the browser from scrolling the transformed strip sideways.
    const target = event.target.getBoundingClientRect();
    if (target.left < 12 || target.right > width - 12) land(panels.indexOf(panel));
  });
  window.addEventListener('load', () => {
    // The browser's own fragment scroll runs after our first landing and uses the strip's layout offsets.
    const dest = width && destination();
    if (dest && anchorLive) {
      anchoring();
      requestAnimationFrame(() => { if (anchorLive && width) land(dest.index); });
    }
  });
  window.addEventListener('resize', refresh);
  window.addEventListener('scroll', schedule, { passive: true });
  eligible.addEventListener('change', refresh);
  refresh();
})();
