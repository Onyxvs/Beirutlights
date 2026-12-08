/* Beirut Lights — cart page: quantity steppers and the governorate picker save on change.
   Every form also works without JavaScript (the "تحديث" / "احسب" buttons). */
(() => {
    'use strict';

    document.querySelectorAll('[data-qty-form]').forEach((form) => {
        const input = form.querySelector('input[name="quantity"]');
        const max = parseInt(input.max, 10) || 99;
        let timer = 0;
        const save = () => {
            clearTimeout(timer);
            timer = setTimeout(() => { form.classList.add('is-busy'); form.requestSubmit(); }, 350);
        };
        form.querySelectorAll('[data-step]').forEach((btn) => {
            btn.addEventListener('click', () => {
                const next = (parseInt(input.value, 10) || 1) + parseInt(btn.dataset.step, 10);
                if (next < 1 || next > max) return; // removing is the ✕ button's job
                input.value = next;
                save();
            });
        });
        input.addEventListener('change', () => {
            const value = Math.min(Math.max(parseInt(input.value, 10) || 1, 1), max);
            input.value = value;
            save();
        });
    });

    document.querySelectorAll('[data-autosubmit-form] select').forEach((select) => {
        select.addEventListener('change', () => select.form.requestSubmit());
    });
})();
