/* ==========================================================================
   Beirut Lights — hero promotional video
   • The poster <img> is the first paint; the video file is only requested
     after the page has loaded (480p on phones, 720p or 1080p elsewhere).
   • Reduced motion or Save-Data: nothing autoplays; the button starts it.
   • Pauses while off-screen or in a background tab, and has a pause/play
     button, since the loop runs longer than five seconds (WCAG 2.2.2).
   ========================================================================== */
(() => {
    'use strict';

    const frame = document.querySelector('[data-promo]');
    const video = frame && frame.querySelector('[data-promo-video]');
    const toggle = frame && frame.querySelector('[data-promo-toggle]');
    if (!video || !toggle || !video.canPlayType('video/mp4')) return; // the poster stays

    const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    const phone = window.matchMedia('(max-width: 767px)');
    const saveData = Boolean(navigator.connection && navigator.connection.saveData);

    let paused = reduceMotion.matches || saveData; // the visitor's choice (or their settings)
    let inView = true;
    let pageReady = document.readyState === 'complete';
    let loaded = false;

    function load() {
        if (loaded) return;
        loaded = true;
        video.preload = 'auto';
        // Full-bleed on wide screens: 1080p once the rendered width exceeds ~1500 device pixels.
        const devicePx = window.innerWidth * Math.min(window.devicePixelRatio || 1, 2);
        video.src = phone.matches ? video.dataset.srcMobile
            : devicePx > 1500 && video.dataset.srcHd ? video.dataset.srcHd
            : video.dataset.src;
    }

    function syncButton() {
        toggle.classList.toggle('is-paused', paused);
        toggle.setAttribute('aria-label', paused ? toggle.dataset.labelPlay : toggle.dataset.labelPause);
    }

    function update() {
        syncButton();
        if (!paused && inView && !document.hidden && pageReady) {
            load();
            const attempt = video.play();
            if (attempt) {
                attempt.catch((err) => {
                    // Autoplay refused by the browser: keep the poster and offer the play button.
                    if (err && err.name === 'NotAllowedError') { paused = true; syncButton(); }
                });
            }
        } else if (!video.paused) {
            video.pause();
        }
    }

    video.addEventListener('playing', () => frame.classList.add('is-playing'), { once: true });
    toggle.addEventListener('click', () => { paused = !paused; update(); });
    toggle.hidden = false;

    if ('IntersectionObserver' in window) {
        new IntersectionObserver(([entry]) => { inView = entry.isIntersecting; update(); }, { threshold: 0.15 })
            .observe(frame);
    }
    document.addEventListener('visibilitychange', update);
    reduceMotion.addEventListener('change', () => { if (reduceMotion.matches) { paused = true; update(); } });

    if (pageReady) update();
    else window.addEventListener('load', () => { pageReady = true; update(); }, { once: true });
})();
