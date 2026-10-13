/* ==========================================================================
   Beirut Lights — pointer-responsive product scenes
   Writes CSS custom properties only:
     stage  → --px / --py  (normalised −1…1, drives background depth + glow)
     .tilt  → --rx / --ry / --tx / --ty (product perspective)
   Scroll animation (GSAP) transforms *different*, outer wrapper elements,
   so the two systems never fight over the same transform.
   ========================================================================== */
(() => {
    'use strict';

    const stages = [...document.querySelectorAll('[data-pointer-stage]')];
    if (!stages.length) return;

    const finePointer = window.matchMedia('(hover: hover) and (pointer: fine)');
    const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    const EASE = 0.075;           // smoothing per frame (~60fps)
    const EPSILON = 0.0008;       // stop the loop once settled
    const MAX_ROT_Y = 7;          // degrees
    const MAX_ROT_X = 4.5;
    const MAX_SHIFT_X = 12;       // px
    const MAX_SHIFT_Y = 8;

    // Background layers read their depth factor from CSS.
    document.querySelectorAll('[data-depth]').forEach((el) => el.style.setProperty('--depth', el.dataset.depth));

    const viewportStrength = () => {
        const w = window.innerWidth;
        return w >= 1200 ? 1 : w >= 1024 ? 0.75 : 0.55;
    };

    class PointerStage {
        constructor(stage) {
            this.stage = stage;
            this.tilts = [...stage.querySelectorAll('[data-tilt]')].map((el) => ({
                el,
                strength: Number(el.dataset.tiltStrength) || 1
            }));
            this.target = { x: 0, y: 0 };
            this.current = { x: 0, y: 0 };
            this.visible = true;
            this.raf = 0;
            this.enabled = false;
            this.strength = viewportStrength();

            this.onMove = this.onMove.bind(this);
            this.onLeave = this.onLeave.bind(this);
            this.tick = this.tick.bind(this);
        }

        enable() {
            if (this.enabled) return;
            this.enabled = true;
            this.stage.addEventListener('pointermove', this.onMove, { passive: true });
            this.stage.addEventListener('pointerleave', this.onLeave, { passive: true });
        }

        disable() {
            if (!this.enabled) return;
            this.enabled = false;
            this.stage.removeEventListener('pointermove', this.onMove);
            this.stage.removeEventListener('pointerleave', this.onLeave);
            cancelAnimationFrame(this.raf);
            this.raf = 0;
            this.target.x = this.target.y = this.current.x = this.current.y = 0;
            this.clear();
        }

        onMove(e) {
            if (e.pointerType === 'touch' || !this.visible) return;
            const r = this.stage.getBoundingClientRect();
            if (!r.width || !r.height) return;
            this.target.x = clamp(((e.clientX - r.left) / r.width) * 2 - 1);
            this.target.y = clamp(((e.clientY - r.top) / r.height) * 2 - 1);
            this.kick();
        }

        onLeave() {
            this.target.x = 0;
            this.target.y = 0;
            this.kick();
        }

        setVisible(visible) {
            this.visible = visible;
            this.stage.classList.toggle('is-offscreen', !visible);
            if (!visible) this.onLeave();
        }

        kick() {
            if (!this.raf && this.enabled) this.raf = requestAnimationFrame(this.tick);
        }

        tick() {
            const c = this.current;
            const t = this.target;
            c.x += (t.x - c.x) * EASE;
            c.y += (t.y - c.y) * EASE;
            const settled = Math.abs(t.x - c.x) < EPSILON && Math.abs(t.y - c.y) < EPSILON;
            if (settled) { c.x = t.x; c.y = t.y; }
            this.write(c.x, c.y);
            this.raf = settled ? 0 : requestAnimationFrame(this.tick);
        }

        write(x, y) {
            const s = this.strength;
            const style = this.stage.style;
            style.setProperty('--px', x.toFixed(4));
            style.setProperty('--py', y.toFixed(4));
            for (const { el, strength } of this.tilts) {
                const k = s * strength;
                // Horizontal movement turns the product toward the pointer; vertical movement tilts it.
                el.style.setProperty('--ry', `${(x * MAX_ROT_Y * k).toFixed(3)}deg`);
                el.style.setProperty('--rx', `${(-y * MAX_ROT_X * k).toFixed(3)}deg`);
                el.style.setProperty('--tx', `${(x * MAX_SHIFT_X * k).toFixed(2)}px`);
                el.style.setProperty('--ty', `${(y * MAX_SHIFT_Y * k).toFixed(2)}px`);
            }
        }

        clear() {
            const style = this.stage.style;
            style.removeProperty('--px');
            style.removeProperty('--py');
            for (const { el } of this.tilts) {
                ['--rx', '--ry', '--tx', '--ty'].forEach((p) => el.style.removeProperty(p));
            }
        }
    }

    const controllers = stages.map((s) => new PointerStage(s));

    // Only animate scenes that are on screen; this also pauses the idle CSS loops off-screen.
    if ('IntersectionObserver' in window) {
        const io = new IntersectionObserver((entries) => {
            for (const entry of entries) {
                const ctl = controllers.find((c) => c.stage === entry.target);
                ctl?.setVisible(entry.isIntersecting);
            }
        }, { threshold: 0 });
        controllers.forEach((c) => io.observe(c.stage));
    }

    const sync = () => {
        const allow = finePointer.matches && !reduceMotion.matches;
        controllers.forEach((c) => (allow ? c.enable() : c.disable()));
    };
    finePointer.addEventListener('change', sync);
    reduceMotion.addEventListener('change', sync);
    window.addEventListener('resize', () => {
        const s = viewportStrength();
        controllers.forEach((c) => { c.strength = s; });
    }, { passive: true });
    sync();

    function clamp(v) { return v < -1 ? -1 : v > 1 ? 1 : v; }
})();
