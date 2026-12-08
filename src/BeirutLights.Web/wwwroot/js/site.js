/* Beirut Lights — shared UI: header state, drawer navigation, search, reveals. */
(() => {
    'use strict';

    const root = document.documentElement;
    const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    const header = document.querySelector('[data-header]');

    /* ---------- Header: solid background after scroll + theme of the section beneath ---------- */
    if (header) {
        const themed = [...document.querySelectorAll('[data-header-theme]')];
        const fallback = root.dataset.theme === 'dark' ? 'dark' : 'light';
        let ticking = false;

        const update = () => {
            ticking = false;
            const probe = header.offsetHeight / 2;
            let theme = fallback;
            for (const el of themed) {
                const r = el.getBoundingClientRect();
                if (r.top <= probe && r.bottom > probe) { theme = el.dataset.headerTheme; break; }
            }
            if (header.dataset.on !== theme) header.dataset.on = theme;
            header.classList.toggle('is-scrolled', window.scrollY > 24);
        };
        const request = () => { if (!ticking) { ticking = true; requestAnimationFrame(update); } };

        window.addEventListener('scroll', request, { passive: true });
        window.addEventListener('resize', request, { passive: true });
        update();
    }

    /* ---------- Drawer navigation (tablet / mobile) ---------- */
    const navToggle = document.querySelector('[data-nav-toggle]');
    const nav = document.querySelector('[data-nav]');
    if (header && navToggle && nav) {
        const setOpen = (open) => {
            header.classList.toggle('is-open', open);
            navToggle.setAttribute('aria-expanded', String(open));
            navToggle.setAttribute('aria-label', open ? 'إغلاق القائمة' : 'فتح القائمة');
            document.body.style.overflow = open ? 'hidden' : '';
            if (open) nav.querySelector('a')?.focus({ preventScroll: true });
        };
        navToggle.addEventListener('click', () => setOpen(!header.classList.contains('is-open')));
        nav.addEventListener('click', (e) => { if (e.target.closest('a')) setOpen(false); });
        // The dimmed backdrop is the header's own ::after, so a click on it targets the header itself.
        header.addEventListener('click', (e) => { if (e.target === header && header.classList.contains('is-open')) setOpen(false); });
        document.addEventListener('keydown', (e) => {
            if (e.key === 'Escape' && header.classList.contains('is-open')) { setOpen(false); navToggle.focus(); }
        });
        window.matchMedia('(min-width: 901px)').addEventListener('change', (e) => { if (e.matches) setOpen(false); });
    }

    /* ---------- Search panel ---------- */
    const searchToggle = document.querySelector('[data-search-toggle]');
    const search = document.querySelector('[data-search]');
    if (searchToggle && search) {
        searchToggle.addEventListener('click', (e) => {
            e.preventDefault();
            const open = search.hidden;
            search.hidden = !open;
            searchToggle.setAttribute('aria-expanded', String(open));
            header?.classList.toggle('is-scrolled', open || window.scrollY > 24);
            if (open) search.querySelector('input')?.focus();
        });
        search.addEventListener('keydown', (e) => {
            if (e.key === 'Escape') { search.hidden = true; searchToggle.setAttribute('aria-expanded', 'false'); searchToggle.focus(); }
        });
    }

    /* ---------- Back to top ---------- */
    const toTop = document.querySelector('[data-to-top]');
    if (toTop) {
        const sync = () => toTop.classList.toggle('is-on', window.scrollY > 700);
        window.addEventListener('scroll', sync, { passive: true });
        sync();
        toTop.addEventListener('click', () => window.scrollTo({ top: 0, behavior: reduceMotion.matches ? 'auto' : 'smooth' }));
    }

    /* ---------- Sort select submits immediately (the button remains for no-JS) ---------- */
    document.querySelectorAll('select[data-autosubmit]').forEach((select) => {
        select.addEventListener('change', () => select.form?.requestSubmit());
    });

    /* ---------- Entrance reveals (content is visible without JS or with reduced motion) ---------- */
    const revealables = document.querySelectorAll('[data-reveal]');
    if (revealables.length && 'IntersectionObserver' in window && !reduceMotion.matches) {
        root.classList.add('reveal-ready');
        const io = new IntersectionObserver((entries) => {
            for (const entry of entries) {
                if (!entry.isIntersecting) continue;
                entry.target.classList.add('is-revealed');
                io.unobserve(entry.target);
            }
        }, { rootMargin: '0px 0px -8% 0px', threshold: 0.12 });
        revealables.forEach((el) => io.observe(el));
        // Anything already above the fold (e.g. after an anchor jump) reveals at once.
        window.addEventListener('pageshow', () => revealables.forEach((el) => {
            if (el.getBoundingClientRect().top < window.innerHeight) el.classList.add('is-revealed');
        }), { once: true });
    }

    /* ---------- Page visibility: lets CSS pause idle loops in background tabs ---------- */
    document.addEventListener('visibilitychange', () => root.classList.toggle('is-hidden', document.hidden));
})();
