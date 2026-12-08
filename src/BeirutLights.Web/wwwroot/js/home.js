/* Beirut Lights — homepage interactions: reviews slider, counters, WhatsApp form. */
(() => {
    'use strict';

    /* ---------- Reviews slider ---------- */
    const reviews = document.querySelector('[data-reviews]');
    if (reviews) {
        document.querySelectorAll('[data-reviews-dir]').forEach((btn) => {
            btn.addEventListener('click', () => {
                const dir = parseInt(btn.dataset.reviewsDir, 10) || 1;
                const card = reviews.querySelector('.hm-rev');
                const step = card ? card.offsetWidth + 22 : reviews.clientWidth * 0.8;
                reviews.scrollBy({ left: dir * step, behavior: 'smooth' });
            });
        });
    }

    /* ---------- Counters ---------- */
    const counters = document.querySelectorAll('[data-count]');
    if (counters.length && 'IntersectionObserver' in window) {
        const io = new IntersectionObserver((entries) => {
            for (const entry of entries) {
                if (!entry.isIntersecting) continue;
                const el = entry.target;
                const end = parseInt(el.dataset.count, 10);
                if (Number.isNaN(end)) { io.unobserve(el); continue; }
                const plus = el.textContent.includes('+');
                let start = null;
                const step = (t) => {
                    start ??= t;
                    const k = Math.min((t - start) / 1200, 1);
                    el.textContent = (plus ? '+' : '') + Math.round(end * k);
                    if (k < 1) requestAnimationFrame(step);
                };
                requestAnimationFrame(step);
                io.unobserve(el);
            }
        }, { threshold: 0.3 });
        counters.forEach((el) => io.observe(el));
    }

    /* ---------- Contact form -> WhatsApp ---------- */
    const form = document.querySelector('[data-whatsapp-form]');
    if (form) {
        form.addEventListener('submit', (e) => {
            e.preventDefault();
            const name = form.querySelector('[name="name"]')?.value?.trim() || '';
            const phone = form.querySelector('[name="phone"]')?.value?.trim() || '';
            const type = form.querySelector('[name="type"]')?.value?.trim() || '';
            const message = form.querySelector('[name="message"]')?.value?.trim() || '';
            const error = form.querySelector('[data-form-error]');
            if (!name || !phone) {
                if (error) error.hidden = false;
                return;
            }
            if (error) error.hidden = true;
            const text = `الاسم: ${name}\nالهاتف: ${phone}\nنوع الطلب: ${type}\nالرسالة: ${message}`;
            const base = form.dataset.whatsapp || form.action;
            const url = base + (base.includes('?') ? '&' : '?') + 'text=' + encodeURIComponent(text);
            window.open(url, '_blank', 'noopener');
            form.reset();
        });
    }
})();
EOF
echo created