/* Beirut Lights — checkout: show the new-address fields only when needed, keep the delivery fee and total
   in step with the chosen governorate, and prevent double submission. The server recomputes everything;
   if the shown total ever differs, it asks the customer to confirm the new total. */
(() => {
    'use strict';

    const form = document.querySelector('[data-checkout]');
    if (!form) return;

    const fees = JSON.parse(form.dataset.fees || '{}');
    const defaultFee = parseFloat(form.dataset.defaultFee) || 0;
    const threshold = form.dataset.threshold === '' ? null : parseFloat(form.dataset.threshold);
    const freeByCoupon = form.dataset.freeCoupon === '1';
    const afterDiscount = parseFloat(form.dataset.afterDiscount) || 0;
    const prefix = form.dataset.prefix || '';
    const shippingCell = form.querySelector('[data-shipping]');
    const totalCell = form.querySelector('[data-total]');
    const expected = form.querySelector('[data-expected-total]');
    const newFields = form.querySelector('[data-new-address-fields]');
    const select = form.querySelector('[data-governorate-select]');
    const money = (v) => prefix + v.toFixed(2);

    const currentGovernorate = () => {
        const saved = form.querySelector('input[name="AddressId"]:checked');
        if (saved && saved.dataset.governorate) return saved.dataset.governorate;
        return select ? select.value : '';
    };

    const refresh = () => {
        const radio = form.querySelector('input[name="AddressId"]:checked');
        if (newFields) newFields.hidden = !!(radio && radio.value !== '');

        const gov = currentGovernorate();
        if (!gov) {
            shippingCell.innerHTML = '<span class="cart-totals__hint">اختر المحافظة</span>';
            totalCell.textContent = money(afterDiscount);
            expected.value = afterDiscount.toFixed(3);
            return;
        }
        const free = freeByCoupon || (threshold !== null && afterDiscount >= threshold);
        const fee = free ? 0 : (gov in fees ? fees[gov] : defaultFee);
        shippingCell.innerHTML = fee === 0 ? '<span class="cart-totals__free">مجاني</span>' : money(fee);
        const total = afterDiscount + fee;
        totalCell.textContent = money(total);
        expected.value = total.toFixed(3);
    };

    form.addEventListener('change', (e) => {
        if (e.target.name === 'AddressId' || e.target.name === 'Governorate') refresh();
    });
    refresh();

    form.addEventListener('submit', () => {
        const button = form.querySelector('[data-place]');
        // Let this submit go through, then block repeats.
        setTimeout(() => { button.disabled = true; button.textContent = 'جارٍ إرسال الطلب…'; }, 0);
    });
})();
