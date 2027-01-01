// @vitest-environment node
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { JSDOM } from 'jsdom';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

// The sign-up form of a plan with several prices. The amount kept the first price's figure and limits after another price
// was chosen, a quantity typed for one price was still posted with a price that takes none, which the server refuses, and
// a hidden field over its limit made the browser block the button without a word.
const script = readFileSync(join('src', 'Modules', 'CrestApps.OrchardCore.Subscriptions', 'Assets', 'js', 'signup-price.js'), 'utf8');

// What SubscriptionSignup.cshtml renders for a plan sold by the seat, in small teams, at the buyer's own amount, or at one
// fixed price.
const markup = `
<form id="signup-plan">
    <select name="priceId" data-signup-price>
        <option value="team" selected data-custom="false" data-quantity="true" data-amount="20" data-max-quantity="50">Team</option>
        <option value="small" data-custom="false" data-quantity="true" data-amount="25" data-max-quantity="5">Small team</option>
        <option value="own" data-custom="true" data-quantity="false" data-amount="40.5" data-minimum="30" data-maximum="500">Pay what you want</option>
        <option value="any" data-custom="true" data-quantity="false" data-amount="10" data-minimum="0.01">Any amount</option>
        <option value="ask" data-custom="true" data-quantity="false" data-minimum="0.01">Your amount</option>
        <option value="single" data-custom="false" data-quantity="false" data-amount="9">Single</option>
    </select>
    <div class="mb-2 d-none" data-signup-custom><input type="number" step="0.01" min="0.01" name="customAmount" required disabled></div>
    <div class="mb-2" data-signup-quantity><input type="number" min="1" max="50" name="quantity" value="1"></div>
    <button type="submit">Sign up</button>
</form>`;

describe('the sign-up form of a plan', () => {
    let window;

    function open(html = markup, prepare = () => {}) {
        window = new JSDOM(`<!doctype html><body>${html}</body>`, { runScripts: 'outside-only' }).window;
        prepare(window.document);
        window.eval(script);
    }

    const field = name => window.document.querySelector(`[name="${name}"]`);
    const block = name => window.document.querySelector(`[data-signup-${name}]`);
    const posted = () => Object.fromEntries(new window.FormData(window.document.querySelector('form')));

    function choose(price) {
        field('priceId').value = price;
        field('priceId').dispatchEvent(new window.Event('change', { bubbles: true }));
    }

    beforeEach(() => open());
    afterEach(() => window.close());

    it('shows the amount and the limits of the chosen price', () => {
        choose('own');

        expect(block('custom').classList.contains('d-none')).toBe(false);
        expect([field('customAmount').value, field('customAmount').min, field('customAmount').max]).toEqual(['40.5', '30', '500']);
        expect(posted()).toEqual({ priceId: 'own', customAmount: '40.5' });
    });

    it('drops the limits of the last price when the next one has none', () => {
        choose('own');
        choose('any');

        expect([field('customAmount').value, field('customAmount').min, field('customAmount').max]).toEqual(['10', '0.01', '']);
        expect(field('customAmount').validity.valid).toBe(true);
    });

    it('asks for an amount when the chosen price has none', () => {
        choose('own');
        choose('ask');

        expect(field('customAmount').value).toBe('');
        expect(window.document.querySelector('form').checkValidity()).toBe(false);

        field('customAmount').value = '12';

        expect(window.document.querySelector('form').checkValidity()).toBe(true);
    });

    it('does not post a quantity typed for another price', () => {
        field('quantity').value = '3';
        choose('single');

        expect(block('quantity').classList.contains('d-none')).toBe(true);
        expect(posted()).toEqual({ priceId: 'single' });
    });

    it('lets the button work when a field it hides is over its limit', () => {
        field('quantity').value = '99';

        expect(window.document.querySelector('form').checkValidity()).toBe(false);

        choose('single');

        expect(window.document.querySelector('form').checkValidity()).toBe(true);
    });

    it('keeps the quantity between two prices that take one, up to the most the new price allows', () => {
        field('quantity').value = '4';
        choose('small');

        expect([field('quantity').value, field('quantity').max]).toEqual(['4', '5']);

        choose('team');
        field('quantity').value = '40';
        choose('small');

        expect(field('quantity').value).toBe('5');
        expect(posted()).toEqual({ priceId: 'small', quantity: '5' });
    });

    // The browser fills the form in again when the buyer comes back to the page, and raises no change event.
    it('follows a price the browser had already chosen when the page opened', () => {
        window.close();
        open(markup, document => { document.querySelector('[name="priceId"]').value = 'own'; });

        expect(block('custom').classList.contains('d-none')).toBe(false);
        expect(posted()).toEqual({ priceId: 'own', customAmount: '40.5' });
    });

    it('follows a price and keeps an amount the browser fills in after the script has run', () => {
        field('priceId').value = 'own';
        field('customAmount').value = '75';
        window.dispatchEvent(new window.Event('pageshow'));

        expect(block('custom').classList.contains('d-none')).toBe(false);
        expect(block('quantity').classList.contains('d-none')).toBe(true);
        expect(posted()).toEqual({ priceId: 'own', customAmount: '75' });
    });

    it('keeps an amount that is the same as the amount of the price the page opened with', () => {
        window.close();
        open(`
            <form id="signup-gift">
                <select name="priceId" data-signup-price>
                    <option value="friend" selected data-custom="true" data-quantity="false" data-amount="20">Friend</option>
                    <option value="any" data-custom="true" data-quantity="false" data-amount="10">Any amount</option>
                </select>
                <div data-signup-custom><input type="number" name="customAmount" value="20"></div>
            </form>`);
        choose('any');

        expect(posted()).toEqual({ priceId: 'any', customAmount: '10' });

        field('customAmount').value = '20';
        window.dispatchEvent(new window.Event('pageshow'));

        expect(posted()).toEqual({ priceId: 'any', customAmount: '20' });
    });

    it('leaves a plan with one price as the page shows it', () => {
        window.close();
        open('<form id="signup-one"><input type="hidden" name="priceId" value="own"><div data-signup-custom><input type="number" name="customAmount" value="40"></div></form>');

        expect(posted()).toEqual({ priceId: 'own', customAmount: '40' });
    });
});
