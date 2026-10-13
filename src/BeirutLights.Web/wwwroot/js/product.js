/* Beirut Lights — product page: gallery thumbnails and quantity stepper. */
(() => {
    'use strict';

    const gallery = document.querySelector('[data-gallery]');
    const main = gallery?.querySelector('[data-gallery-main]');
    if (gallery && main) {
        gallery.addEventListener('click', (e) => {
            const thumb = e.target.closest('[data-gallery-thumb]');
            if (!thumb) return;
            e.preventDefault();
            if (thumb.getAttribute('aria-current') === 'true') return;

            gallery.querySelectorAll('[data-gallery-thumb]').forEach((t) => t.removeAttribute('aria-current'));
            thumb.setAttribute('aria-current', 'true');

            main.classList.add('is-swapping');
            const next = new Image();
            next.srcset = thumb.dataset.srcset || '';
            next.sizes = main.sizes;
            next.src = thumb.dataset.src;
            const swap = () => {
                if (thumb.dataset.srcset) main.srcset = thumb.dataset.srcset; else main.removeAttribute('srcset');
                main.src = thumb.dataset.src;
                main.classList.remove('is-swapping');
            };
            (next.decode ? next.decode() : Promise.resolve()).then(swap, swap);
        });
    }

    document.querySelectorAll('.qty').forEach((qty) => {
        const input = qty.querySelector('input');
        qty.addEventListener('click', (e) => {
            const btn = e.target.closest('[data-qty-step]');
            if (!btn || !input) return;
            const min = Number(input.min) || 1;
            const max = Number(input.max) || 9999;
            const value = Math.min(max, Math.max(min, (Number(input.value) || min) + Number(btn.dataset.qtyStep)));
            input.value = String(value);
        });
    });
})();
