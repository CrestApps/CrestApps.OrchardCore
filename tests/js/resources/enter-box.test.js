import { JSDOM, VirtualConsole } from 'jsdom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { bindEnterBoxes } from '../../../src/Modules/CrestApps.OrchardCore.Resources/Assets/js/browser/enter.js';

// In the checkout, Enter in the box of a promotion code pressed "Pay now", the first submit button of the form: the shopper
// paid the full price and the code was dropped. A box with data-enter-box takes Enter for its own button.
describe('Enter in a [data-enter-box]', () => {
    let document;
    let pressed;
    let posts;
    let stopped;

    beforeEach(() => {
        const dom = new JSDOM(`
            <form>
                <input id="other">
                <button type="submit" value="pay">Pay now</button>
                <div data-enter-box>
                    <input id="code"><input id="agree" type="checkbox"><textarea id="note"></textarea>
                    <button type="button" value="help">?</button>
                    <button type="submit" value="apply">Apply</button>
                </div>
                <div data-enter-box><input id="lonely"></div>
            </form>`, { virtualConsole: new VirtualConsole() });

        document = dom.window.document;
        pressed = [];
        document.addEventListener('click', event => pressed.push(event.target.value));
        // jsdom leaves no page, and only says so on the console: what a browser would post is counted here.
        posts = 0;
        stopped = false;
        document.addEventListener('submit', event => {
            if (stopped) {
                event.preventDefault();
            } else {
                posts++;
            }
        });
        bindEnterBoxes(document);
    });

    // Returns whether the browser goes on and presses the form's first submit button.
    function press(id, options = {}) {
        const event = new document.defaultView.KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true, ...options });

        return document.getElementById(id).dispatchEvent(event);
    }

    it('presses the box\'s own submit button, and not the first one of the form', () => {
        expect(press('code')).toBe(false);
        expect(pressed).toEqual(['apply']);
    });

    it('leaves every other field of the form, and every other key, to the browser', () => {
        expect(press('other')).toBe(true);
        expect(press('code', { key: 'a' })).toBe(true);
        expect(press('note')).toBe(true);
        expect(pressed).toEqual([]);
    });

    it('presses once while the key is held, and never the form\'s first button instead', () => {
        press('code');

        expect(press('code', { repeat: true })).toBe(false);
        expect(pressed).toEqual(['apply']);
    });

    it('sends one post when Enter is pressed again before the site has answered', () => {
        press('code');

        expect(press('code')).toBe(false);
        expect(posts).toBe(1);
    });

    // The browser says nothing when somebody stops loading the answer, so Enter must not stay dead after it.
    it('presses again once the code was corrected, or after a few seconds', () => {
        vi.useFakeTimers();
        press('code');
        document.getElementById('code').dispatchEvent(new document.defaultView.Event('input', { bubbles: true }));
        press('code');
        expect(posts).toBe(2);

        press('code');
        expect(posts).toBe(2);
        vi.advanceTimersByTime(5000);
        press('code');
        expect(posts).toBe(3);
        vi.useRealTimers();
    });

    it('presses again when the submit was stopped, and on a page the browser brings back', () => {
        stopped = true;
        press('code');
        stopped = false;
        press('code');
        expect(posts).toBe(1);

        document.defaultView.dispatchEvent(new document.defaultView.PageTransitionEvent('pageshow', { persisted: true }));
        press('code');
        expect(posts).toBe(2);
    });

    it('does nothing, rather than press the first button, while its own is off or missing', () => {
        document.querySelector('[value="apply"]').disabled = true;

        expect(press('code')).toBe(false);
        expect(press('lonely')).toBe(false);
        expect(pressed).toEqual([]);
    });

    it('leaves the Enter that accepts a word of an input method alone', () => {
        expect(press('code', { isComposing: true })).toBe(true);
        expect(press('code', { keyCode: 229 })).toBe(true);
        expect(pressed).toEqual([]);
    });
});
