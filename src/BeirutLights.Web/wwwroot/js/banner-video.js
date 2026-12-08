/* ==========================================================================
   Beirut Lights — background video in a banner (the homepage offer banner)
   • The banner's picture is the cover; the video file is only requested when
     the banner comes near the screen.
   • Reduced motion or Save-Data: nothing autoplays; the button starts it.
   • Pauses while off-screen or in a background tab, and has a pause/play
     button, since the loop runs longer than five seconds (WCAG 2.2.2).
   ========================================================================== */
(() => {
    'use strict';

    const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    const saveData = Boolean(navigator.connection && navigator.connection.saveData);

    document.querySelectorAll('[data-banner]').forEach((frame) => {
        const video = frame.querySelector('[data-banner-video]');
        const toggle = frame.querySelector('[data-banner-toggle]');
        if (!video || !toggle || !video.dataset.src) return;

        let paused = reduceMotion.matches || saveData;
        let inView = false;
        let loaded = false;

        function load() {
            if (loaded) return;
            loaded = true;
            video.preload = 'auto';
            video.src = video.dataset.src;
        }

        function syncButton() {
            toggle.classList.toggle('is-paused', paused);
            toggle.setAttribute('aria-label', paused ? toggle.dataset.labelPlay : toggle.dataset.labelPause);
        }

        function update() {
            syncButton();
            if (!paused && inView && !document.hidden) {
                load();
                const attempt = video.play();
                if (attempt) {
                    attempt.catch((err) => {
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
            // Start loading a little before the banner scrolls into view.
            new IntersectionObserver(([entry]) => { inView = entry.isIntersecting; update(); }, { rootMargin: '200px 0px' })
                .observe(frame);
        } else {
            inView = true;
        }
        document.addEventListener('visibilitychange', update);
        reduceMotion.addEventListener('change', () => { if (reduceMotion.matches) { paused = true; update(); } });
        update();
    });
})();
