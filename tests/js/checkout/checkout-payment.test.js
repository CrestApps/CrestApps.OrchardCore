import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

// Just enough of the DOM for the payment step's method switch: elements with attributes, text, a class list and change
// listeners, found by the selectors the script uses.
class FakeElement {
    constructor(attributes = {}, text = '') {
        this.attributes = new Map(Object.entries(attributes));
        this.textContent = text;
        this.checked = false;
        this.listeners = {};
        this.classes = new Set();
        this.classList = {
            toggle: (name, force) => (force ? this.classes.add(name) : this.classes.delete(name)),
        };
    }

    getAttribute(name) { return this.attributes.has(name) ? this.attributes.get(name) : null; }
    setAttribute(name, value) { this.attributes.set(name, String(value)); }
    hasAttribute(name) { return this.attributes.has(name); }
    addEventListener(type, listener) { this.listeners[type] = listener; }
}

function createPage() {
    const card = new FakeElement({ value: 'stripe' });
    const payLater = new FakeElement({ value: 'pay-later', 'data-defers-payment': 'true' });
    const submitLabel = new FakeElement({}, 'Pay now');
    const dueLabel = new FakeElement({ 'data-checkout-due-label': '', 'data-deferred-text': 'Due later' }, 'Due now');
    const radios = [card, payLater];

    globalThis.document = {
        querySelector(selector) {
            if (selector === 'input[name="checkout-payment-method"]:checked') {
                return radios.find(radio => radio.checked) ?? null;
            }

            return selector === '#checkout-submit .checkout-submit-label' ? submitLabel : null;
        },
        querySelectorAll(selector) {
            if (selector === 'input[name="checkout-payment-method"]') {
                return radios;
            }

            return selector === '[data-checkout-due-label]' ? [dueLabel] : [];
        },
        getElementById: () => null,
    };

    globalThis.window = globalThis;

    return { card, payLater, submitLabel, dueLabel };
}

function choose(page, radio) {
    page.card.checked = radio === page.card;
    page.payLater.checked = radio === page.payLater;
    radio.listeners.change();
}

describe('checkout payment method switch', () => {
    let page;

    beforeEach(async () => {
        page = createPage();
        await import('../../../src/Modules/CrestApps.OrchardCore.Checkout/Assets/js/checkout-payment.js');
        page.card.checked = true;
        globalThis.checkoutPayment.initialize({ deferredSubmitLabel: 'Place order' });
    });

    it('keeps the page\'s own words for a method that pays now', () => {
        expect(page.submitLabel.textContent).toBe('Pay now');
        expect(page.dueLabel.textContent).toBe('Due now');
    });

    it('says the order is placed and the total is due later for a method that collects nothing now', () => {
        choose(page, page.payLater);

        expect(page.submitLabel.textContent).toBe('Place order');
        expect(page.dueLabel.textContent).toBe('Due later');
    });

    it('puts the page\'s own words back when a method that pays now is chosen again', () => {
        choose(page, page.payLater);
        choose(page, page.card);

        expect(page.submitLabel.textContent).toBe('Pay now');
        expect(page.dueLabel.textContent).toBe('Due now');
    });
});

// Issue 1798, item 1: a payment can be declined after it was begun, and the checkout then stays open. The status poll says so,
// and the page is shown again to pay another way; it used to come back without a word about the decline.
describe('checkout payment poll of a checkout that stays open', () => {
    let page;
    let storage;
    let loaded;

    beforeEach(async () => {
        page = createPage();
        storage = new Map();
        loaded = [];
        vi.stubGlobal('sessionStorage', {
            getItem: key => storage.get(key) ?? null,
            setItem: (key, value) => storage.set(key, value),
            removeItem: key => storage.delete(key),
        });
        // The buyer used the theme's skip link. Loading this address as it is would only scroll to the fragment.
        vi.stubGlobal('location', {
            href: 'https://shop.test/Checkout/1/Payment?from=link#main-content',
            pathname: '/Checkout/1/Payment',
            search: '?from=link',
            hash: '#main-content',
            assign: url => loaded.push(url),
        });

        await import('../../../src/Modules/CrestApps.OrchardCore.Checkout/Assets/js/checkout-payment.js');
        page.card.checked = true;
        globalThis.checkoutPayment.initialize({ beginEndpoint: '/begin', statusEndpoint: '/status' });
    });

    afterEach(() => vi.unstubAllGlobals());

    function answerStatusWith(payload) {
        vi.stubGlobal('fetch', async url => ({
            ok: true,
            status: 200,
            headers: { get: () => null },
            json: async () => (url === '/begin' ? { steps: [] } : payload),
        }));
    }

    it('shows the page again with why the payment did not go through', async () => {
        answerStatusWith({ status: 'Blocked', completed: false, blockingStepKey: 'Payment', errorMessage: 'The payment was declined.' });

        await globalThis.checkoutPayment.submit('stripe');

        expect(loaded).toEqual(['/Checkout/1/Payment?from=link']);
        expect([...storage.values()]).toEqual(['The payment was declined.']);
    });

    it('shows the page again without a message when a step was missed', async () => {
        answerStatusWith({ status: 'Blocked', completed: false, blockingStepKey: 'Contact', errorMessage: null });

        await globalThis.checkoutPayment.submit('stripe');

        expect(loaded).toHaveLength(1);
        expect([...storage.values()]).toEqual(['']);
    });
});
