/* ==========================================================================
   Beirut Lights — scroll-driven cinematic timelines (GSAP + ScrollTrigger)

   • gsap.matchMedia() builds one set of timelines per breakpoint and reverts
     them completely (pins, inline styles, triggers) when the breakpoint or the
     reduced-motion preference changes — no duplicate timelines, no leftovers.
   • html.motion switches the CSS from the static layout to the cinematic one;
     without GSAP, or with reduced motion, the static layout stays in place.
   • Only three sequences are pinned (hero, transformation, environments), and
     on phones only the hero is.
   ========================================================================== */
(() => {
    'use strict';

    const root = document.documentElement;
    const { gsap, ScrollTrigger } = window;
    if (!gsap || !ScrollTrigger) { root.classList.remove('motion'); return; } // static layout remains

    gsap.registerPlugin(ScrollTrigger);
    ScrollTrigger.config({ ignoreMobileResize: true });

    const $ = (sel, ctx = document) => ctx.querySelector(sel);
    const $$ = (sel, ctx = document) => [...ctx.querySelectorAll(sel)];
    const vh = () => window.innerHeight;
    const vw = () => window.innerWidth;

    // Scene palettes are CSS custom properties (--b1/--b2 background, --c1…--c4 ambient light)
    // written by Razor from the packaging colours; GSAP tweens them as colours.
    const PALETTE_KEYS = ['--b1', '--b2', '--c1', '--c2', '--c3', '--c4'];
    const readPalette = (el) => {
        const cs = getComputedStyle(el);
        return Object.fromEntries(PALETTE_KEYS.map((k) => [k, cs.getPropertyValue(k).trim()]));
    };
    const parsePalette = (str) => Object.fromEntries((str || '').split(';')
        .map((pair) => pair.split(':').map((x) => x.trim()))
        .filter(([k, v]) => PALETTE_KEYS.includes(k) && v));

    // Palette tweens always target a *child* of the element that carries the Razor-written inline
    // variables (the scene's stage). matchMedia revert removes tweened custom properties, and the
    // stage then simply inherits the server-rendered palette again.

    // Scrub a stage through a sequence of palettes (used where nothing is pinned, e.g. on phones).
    // Each palette is *held* while its content is on screen and the change happens in a short
    // window in between — a long RGB blend between complementary colours would pass through grey.
    function paletteJourney(trigger, target, palettes) {
        if (palettes.length < 2) return;
        const HOLD = 0.62;
        const SWITCH = 0.38;
        const tl = gsap.timeline({
            defaults: { ease: 'none' },
            scrollTrigger: { trigger, start: 'top top', end: 'bottom bottom', scrub: 0.5 }
        });
        tl.to({}, { duration: HOLD });
        palettes.slice(1).forEach((pal) => {
            tl.to(target, { ...pal, duration: SWITCH, ease: 'sine.inOut' });
            tl.to({}, { duration: HOLD });
        });
    }

    // Floating packshots drift away from the centre as the camera "moves in"; near ones faster.
    function driftFloaters(tl, stage, at, length) {
        $$('[data-floater]', stage).forEach((el) => {
            const far = el.dataset.far === '1';
            const r = el.getBoundingClientRect();
            const s = stage.getBoundingClientRect();
            const side = (r.left + r.width / 2) < (s.left + s.width / 2) ? -1 : 1;
            tl.to(el, far
                ? { x: side * vw() * 0.05, y: -vh() * 0.14, scale: 1.12, rotation: side * 6, duration: length * 1.6 }
                : { x: side * vw() * 0.2, y: -vh() * 0.22, scale: 1.3, rotation: side * 12, autoAlpha: 0, duration: length, ease: 'power1.in' },
            at);
        });
    }

    window.__blScroll = true; // tells the inline failsafe in the page head that motion is being handled

    const mm = gsap.matchMedia();
    let ready = false;

    // Build timelines after the first frame has painted, so pin set-up never delays first paint.
    // The timeout covers background tabs, where requestAnimationFrame is paused.
    let started = false;
    const start = () => { if (!started) { started = true; init(); } };
    requestAnimationFrame(() => requestAnimationFrame(start));
    setTimeout(start, 300);

    function init() {
        mm.add({
            desktop: '(min-width: 1024px)',
            tablet: '(min-width: 768px) and (max-width: 1023px)',
            mobile: '(max-width: 767px)',
            reduce: '(prefers-reduced-motion: reduce)'
        }, (context) => {
            const { desktop, tablet, mobile, reduce } = context.conditions;
            if (reduce) { root.classList.remove('motion'); return; } // static layout, nothing scrubbed

            root.classList.add('motion');
            const cleanups = [];

            cleanups.push(cinema({ desktop, tablet, mobile }));
            cleanups.push(morph({ desktop, tablet, mobile }));
            dawn();
            categories(mobile);
            cleanups.push(spaces({ desktop }));
            brands();
            finale();

            ScrollTrigger.refresh();

            return () => {
                cleanups.forEach((fn) => fn && fn());
                root.classList.remove('motion');
            };
        });
        ready = true;
        alignToHash();
    }

    /* ---------------------------------------------------------------------
       Scenes 1 + 2 · hero → close-up details (pinned)
       --------------------------------------------------------------------- */
    function cinema({ desktop, tablet }) {
        const section = $('[data-scene="cinema"]');
        if (!section) return;
        const stage = $('.cinema__stage', section);
        const figure = $('[data-hero-product]', section);
        const product = $('[data-hero-scroll]', section);
        const copy = $('[data-hero-copy]', section);
        const head = $('[data-craft-head]', section);
        const facts = $$('[data-craft-fact]', section);
        const buy = $('[data-craft-buy]', section);
        const cue = $('[data-scroll-cue]', section);
        const arch = $('[data-cinema-arch]', section);
        const veils = $('[data-cinema-veils]', section);

        // Resting glow values live in CSS (.motion .cinema); tweens target the stage, which inherits them.
        gsap.set([head, buy], { autoAlpha: 0, y: 26 });
        gsap.set(facts, { autoAlpha: 0, y: 22 });

        // Horizontal distance that brings the product from its side position to centre stage.
        const toCentre = () => {
            if (!figure || !desktop) return 0;
            const s = stage.getBoundingClientRect();
            const f = figure.getBoundingClientRect();
            return (s.left + s.width / 2) - (f.left + f.width / 2);
        };

        const length = desktop ? 2.6 : tablet ? 2.1 : 1.7;
        const tl = gsap.timeline({
            defaults: { ease: 'none' },
            scrollTrigger: {
                trigger: section,
                start: 'top top',
                end: () => `+=${vh() * length}`,
                pin: stage,
                scrub: 0.8,
                anticipatePin: 1,
                invalidateOnRefresh: true
            }
        });

        // Phase A — the camera moves in: copy recedes, product takes centre, light swells.
        tl.to(cue, { autoAlpha: 0, duration: 0.15 }, 0)
          .to(copy, { autoAlpha: 0, y: -70, duration: 0.7, ease: 'power1.in' }, 0)
          .to(product, {
              x: toCentre,
              y: () => (desktop ? vh() * 0.01 : -vh() * 0.04),
              scale: desktop ? 1.06 : 1.08,
              rotation: -2.5,
              duration: 1.15,
              ease: 'power2.inOut'
          }, 0)
          .to(stage, { '--glow-scale': 1.12, '--glow-o': 1, '--rays-o': 0.95, '--glow-x': '50%', '--glow-y': '50%', duration: 1.15, ease: 'power2.inOut' }, 0)
          .to(arch, { scale: 1.14, autoAlpha: 0.55, duration: 1.4 }, 0)
          .to(veils, { yPercent: -14, duration: 2.6 }, 0)
          // Colour shifts from the hero palette into the warmer close-up palette.
          .to(stage, { ...parsePalette(section.dataset.paletteTo), duration: 1.6, ease: 'sine.inOut' }, 0.3);
        driftFloaters(tl, stage, 0, 1.1);

        // Phase B — details surface around the fixture.
        tl.to(head, { autoAlpha: 1, y: 0, duration: 0.4, ease: 'power2.out' }, 1.0);
        facts.forEach((fact, i) => tl.to(fact, { autoAlpha: 1, y: 0, duration: 0.35, ease: 'power2.out' }, 1.15 + i * 0.2));
        tl.to(product, {
            rotation: 1.5,
            scale: desktop ? 0.96 : tablet ? 0.92 : 0.8,
            y: () => (desktop ? vh() * 0.045 : tablet ? -vh() * 0.28 : vh() * 0.075),
            duration: 1.0,
            ease: 'sine.inOut'
        }, 1.1)
          .to(buy, { autoAlpha: 1, y: 0, duration: 0.35, ease: 'power2.out' }, 1.85)
          .to(stage, { '--glow-scale': 1.3, duration: 0.8 }, 1.4);

        // Hold so the details can be read, then hand over to the next scene.
        tl.to({}, { duration: 0.45 });

    }

    /* ---------------------------------------------------------------------
       Scene 3 · one product transforms into the next
       --------------------------------------------------------------------- */
    function morph({ desktop, tablet, mobile }) {
        const section = $('[data-scene="morph"]');
        if (!section) return;
        const stage = $('[data-morph-stage]', section);
        const items = $$('[data-morph-item]', section);
        const media = items.map((i) => $('[data-morph-media]', i));
        const copies = items.map((i) => $('[data-morph-copy]', i));
        const dots = $$('[data-morph-dot]', section);
        const rings = $('.env__rings', section);
        if (!items.length) return;

        const palettes = items.map(readPalette);

        if (mobile) {
            // Phones: no pin. The section colour travels through each product's palette,
            // and each product rises into its own colour field as it scrolls in.
            paletteJourney(section, stage, palettes);
            items.forEach((item, i) => {
                gsap.fromTo(media[i],
                    { scale: 0.84, yPercent: 12, rotation: i % 2 ? 5 : -5, autoAlpha: 0.3 },
                    { scale: 1, yPercent: 0, rotation: 0, autoAlpha: 1, ease: 'none',
                      scrollTrigger: { trigger: item, start: 'top 92%', end: 'center 60%', scrub: 0.6 } });
                gsap.fromTo(copies[i], { autoAlpha: 0, y: 30 },
                    { autoAlpha: 1, y: 0, ease: 'none',
                      scrollTrigger: { trigger: item, start: 'top 70%', end: 'top 40%', scrub: 0.6 } });
            });
            return;
        }

        section.classList.add('is-pinned-layout');

        const glows = items.map((i) => i.dataset.glow);
        // The stage inherits palette 0 and the resting glow from the section / CSS.
        gsap.set(media.slice(1), { autoAlpha: 0, yPercent: 18, xPercent: 14, scale: 1.16, rotation: 7 });
        gsap.set(copies.slice(1), { autoAlpha: 0, y: 44 });

        const HOLD = 0.45;
        const STEP = 1.25;
        const tl = gsap.timeline({
            defaults: { ease: 'none' },
            scrollTrigger: {
                trigger: section,
                start: 'top top',
                end: () => `+=${vh() * (items.length - 1) * (desktop ? 1.05 : 0.9)}`,
                pin: stage,
                scrub: 0.8,
                anticipatePin: 1,
                invalidateOnRefresh: true,
                snap: { snapTo: 'labels', duration: { min: 0.3, max: 0.8 }, delay: 0.15, ease: 'power1.inOut' }
            },
            // Timeline (not trigger) callback, so it keeps firing while the scrub catches up.
            onUpdate: () => paintDots(tl.time())
        });

        tl.addLabel('beat0', 0);
        for (let i = 0; i < items.length - 1; i++) {
            const at = HOLD + i * (STEP + HOLD);
            tl.to(media[i], { autoAlpha: 0, xPercent: -34, yPercent: -10, scale: 0.72, rotation: -9, duration: 0.75, ease: 'power2.in' }, at)
              .to(copies[i], { autoAlpha: 0, y: -40, duration: 0.45, ease: 'power1.in' }, at)
              .to(stage, { '--glow': glows[i + 1], ...palettes[i + 1], duration: 1.1, ease: 'sine.inOut' }, at)
              .to(media[i + 1], { autoAlpha: 1, xPercent: 0, yPercent: 0, scale: 1, rotation: 0, duration: 0.9, ease: 'power2.out' }, at + 0.45)
              .to(copies[i + 1], { autoAlpha: 1, y: 0, duration: 0.55, ease: 'power2.out' }, at + 0.6)
              .addLabel(`beat${i + 1}`, at + STEP);
        }
        tl.to(rings, { rotation: 18, scale: 1.08, duration: tl.duration() }, 0);
        tl.to({}, { duration: HOLD });

        const beatSpan = STEP + HOLD;
        function paintDots(time) {
            dots.forEach((dot, i) => {
                const start = i === 0 ? 0 : HOLD + (i - 1) * beatSpan;
                const fill = i === 0 ? 1 : gsap.utils.clamp(0, 1, (time - start) / STEP);
                dot.style.setProperty('--fill', fill.toFixed(3));
            });
        }
        paintDots(0);

        return () => {
            section.classList.remove('is-pinned-layout');
            dots.forEach((d) => d.style.removeProperty('--fill'));
        };
    }

    /* ---------------------------------------------------------------------
       Dawn · warm light spreads from the night scenes into paper
       --------------------------------------------------------------------- */
    function dawn() {
        const el = $('[data-dawn]');
        if (!el) return;
        gsap.fromTo(el, { '--sun-s': 0.55, '--sun-o': 0.25 }, {
            '--sun-s': 1.3, '--sun-o': 1, ease: 'none',
            scrollTrigger: { trigger: el, start: 'top bottom', end: 'bottom 30%', scrub: true }
        });
    }

    /* ---------------------------------------------------------------------
       Scene 4 · category photography drifts at its own depth
       --------------------------------------------------------------------- */
    function categories(mobile) {
        $$('[data-parallax]').forEach((el) => {
            const amount = Math.abs(Number(el.dataset.parallax) || 8) * (mobile ? 0.5 : 1);
            gsap.fromTo(el, { yPercent: amount / 2 }, {
                yPercent: -amount / 2, ease: 'none',
                scrollTrigger: { trigger: el.closest('.cat-tile') || el, start: 'top bottom', end: 'bottom top', scrub: true }
            });
        });
    }

    /* ---------------------------------------------------------------------
       Scene 6 · the same product across real spaces (pinned on desktop)
       --------------------------------------------------------------------- */
    function spaces({ desktop }) {
        const section = $('[data-scene="spaces"]');
        if (!section) return;
        const stage = $('[data-spaces-stage]', section);
        const frames = $$('[data-space-frame]', section);
        const palettes = frames.map(readPalette);
        if (!desktop) { paletteJourney(section, stage, palettes); return; } // carousel layouts: colour follows the scroll
        const images = frames.map((f) => $('img', f));
        const captions = $$('[data-space-caption]', section);
        if (frames.length < 2) return;

        section.classList.add('is-pinned-layout');
        const closed = 'inset(100% 0% 0% 0% round 26px)';
        const open = 'inset(0% 0% 0% 0% round 26px)';
        gsap.set(frames[0], { clipPath: open });
        gsap.set(frames.slice(1), { clipPath: closed });
        gsap.set(images.slice(1), { scale: 1.18 });

        let active = -1;
        const setActive = (i) => {
            if (i === active) return;
            active = i;
            captions.forEach((c, k) => c.classList.toggle('is-active', k === i));
        };
        setActive(0);

        const STEP = 1.2;
        const tl = gsap.timeline({
            defaults: { ease: 'none' },
            scrollTrigger: {
                trigger: section,
                start: 'top top',
                end: () => `+=${vh() * (frames.length - 1) * 0.85}`,
                pin: stage,
                scrub: 0.8,
                anticipatePin: 1,
                invalidateOnRefresh: true
            },
            onUpdate: () => setActive(Math.min(frames.length - 1, Math.floor((tl.time() + 0.4) / STEP + 0.0001)))
        });
        for (let i = 1; i < frames.length; i++) {
            const at = 0.2 + (i - 1) * STEP;
            tl.to(frames[i], { clipPath: open, duration: 1, ease: 'power2.inOut' }, at)
              .to(images[i], { scale: 1, duration: 1.2, ease: 'power2.out' }, at)
              .to(images[i - 1], { scale: 1.08, duration: 1 }, at)
              .to(stage, { ...palettes[i], duration: 1, ease: 'sine.inOut' }, at);
        }
        tl.to({}, { duration: 0.3 });

        return () => {
            section.classList.remove('is-pinned-layout');
            captions.forEach((c) => c.classList.remove('is-active'));
        };
    }

    /* ---------------------------------------------------------------------
       Scene 7 · brand names glide with the scroll (scrubbed, not looping)
       --------------------------------------------------------------------- */
    function brands() {
        const track = $('[data-brands-track]');
        if (!track) return;
        gsap.fromTo(track, { xPercent: 12 }, {
            xPercent: -22, ease: 'none',
            scrollTrigger: { trigger: track, start: 'top bottom', end: 'bottom top', scrub: true }
        });
    }

    /* ---------------------------------------------------------------------
       Scene 8 · final product rises into the light
       --------------------------------------------------------------------- */
    function finale() {
        const section = $('[data-scene="finale"]');
        if (!section) return;
        const product = $('[data-finale-product]', section);
        gsap.fromTo(product, { yPercent: 35, scale: 0.88, autoAlpha: 0.15 }, {
            yPercent: 0, scale: 1, autoAlpha: 1, ease: 'none',
            scrollTrigger: { trigger: section, start: 'top 85%', end: 'top 25%', scrub: 0.6 }
        });
        $$('[data-floater]', section).forEach((el, i) => {
            gsap.fromTo(el, { y: 80 + i * 30, rotation: i % 2 ? -8 : 8 }, {
                y: -60 - i * 20, rotation: 0, ease: 'none',
                scrollTrigger: { trigger: section, start: 'top bottom', end: 'bottom top', scrub: true }
            });
        });
        gsap.fromTo(section, { '--glow-scale': 0.6, '--glow-o': 0.4 }, {
            '--glow-scale': 1.05, '--glow-o': 0.95, ease: 'none',
            scrollTrigger: { trigger: section, start: 'top bottom', end: 'center center', scrub: true }
        });
    }

    /* ---------------------------------------------------------------------
       Stability: re-measure after fonts load; honour #anchors after pins exist.
       --------------------------------------------------------------------- */
    if (document.fonts?.ready) document.fonts.ready.then(() => ScrollTrigger.refresh());

    // Pins add scroll distance, so a #hash target may have moved by the time everything has loaded.
    // Re-align once — unless the visitor has already started scrolling.
    let userMoved = false;
    const markMoved = () => { userMoved = true; };
    ['wheel', 'touchstart', 'keydown', 'pointerdown'].forEach((t) => window.addEventListener(t, markMoved, { once: true, passive: true }));

    function alignToHash() {
        if (location.hash.length < 2 || userMoved) return;
        const target = document.getElementById(decodeURIComponent(location.hash.slice(1)));
        if (target) requestAnimationFrame(() => target.scrollIntoView({ block: 'start' }));
    }

    // This script may be injected after `load` has already fired; only listen when it has not.
    if (document.readyState !== 'complete') {
        window.addEventListener('load', () => {
            if (!ready) return; // init() will refresh and align itself
            ScrollTrigger.refresh();
            alignToHash();
        }, { once: true });
    }

    // Restore from the back/forward cache with fresh measurements.
    window.addEventListener('pageshow', (e) => { if (e.persisted) ScrollTrigger.refresh(); });
})();
