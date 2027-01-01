// @ts-check
/*
 * The sign-up form of a plan with several prices.
 *
 * The amount and the quantity only apply to some prices, each with limits of its own, so both fields follow the chosen
 * price. A field the price doesn't use is disabled as well as hidden: a hidden field is still posted, and the server refuses
 * a quantity the price doesn't take, and a hidden field over its limit makes the browser block the button without a word.
 */

/**
 * @param {Element | null} block The block of a field.
 * @param {boolean} used Whether the chosen price uses the field.
 * @returns {HTMLInputElement | null} The field, when it is used.
 */
function useField(block, used) {
    const input = block?.querySelector('input');

    if (!input) {
        return null;
    }

    block.classList.toggle('d-none', !used);
    input.disabled = !used;

    return used ? input : null;
}

/**
 * @param {Element} form
 * @param {HTMLSelectElement} select
 * @param {boolean} opening Whether the page is opening, rather than the buyer choosing a price.
 */
function followPrice(form, select, opening) {
    const option = select.selectedOptions[0];

    if (!option) {
        return;
    }

    const { custom, quantity, amount, minimum, maximum, maxQuantity } = option.dataset;
    const amountInput = useField(form.querySelector('[data-signup-custom]'), custom === 'true');
    const quantityInput = useField(form.querySelector('[data-signup-quantity]'), quantity === 'true');

    if (amountInput) {
        amountInput.min = minimum || '';
        amountInput.max = maximum || '';

        // An amount the browser filled in again is the one the buyer left, so it stays. The page writes no amount in a field the
        // default price doesn't use, so an empty field starts at the chosen price's amount.
        if (!opening || amountInput.value === '') {
            amountInput.value = amount || '';
        }
    }

    if (quantityInput) {
        quantityInput.max = maxQuantity || '';

        if (maxQuantity && Number(quantityInput.value) > Number(maxQuantity)) {
            quantityInput.value = maxQuantity;
        }
    }
}

document.querySelectorAll('[data-signup-price]').forEach(element => {
    const select = /** @type {HTMLSelectElement} */ (element);
    const form = select.closest('form');

    select.addEventListener('change', () => followPrice(form, select, false));

    // When the buyer comes back to the page, the browser fills the form in again, raises no change event, and may do it after
    // this script has run.
    window.addEventListener('pageshow', () => followPrice(form, select, true));
    followPrice(form, select, true);
});
