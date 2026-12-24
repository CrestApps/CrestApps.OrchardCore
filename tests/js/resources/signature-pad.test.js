import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { attachSignaturePad, initSignaturePads } from '../../../src/Modules/CrestApps.OrchardCore.Resources/Assets/js/signature-pad.js';

// The shared signature pad of the SignaturePad shape, which Surveys' signature question and Waivers' signing page use:
// wired once however often it is asked, shown when the script runs, and cleared back to an empty value.

/**
 * A stand-in for an element: it keeps the listeners added to it and answers the selectors it was given.
 */
function element({ dataset = {}, one = {}, extra = {} } = {}) {
    const listeners = {};

    return {
        dataset,
        hidden: true,
        listeners,
        events: [],
        addEventListener: (type, listener) => {
            listeners[type] = [...(listeners[type] ?? []), listener];
        },
        dispatchEvent(event) {
            this.events.push(event.type);
        },
        querySelector: (selector) => one[selector] ?? null,
        ...extra,
    };
}

function pad() {
    const context = { setTransform() {}, clearRect() {}, drawImage() {} };
    const canvas = element({ extra: { clientWidth: 300, clientHeight: 120, width: 0, height: 0, getContext: () => context } });
    const input = element({ extra: { value: 'data:image/png;base64,AAAA' } });
    const clear = element();
    const area = element();
    const control = element({ one: { canvas, 'input[type="hidden"]': input, '[data-signature-clear]': clear, '[data-signature-pad]': area } });

    return { canvas, input, clear, area, control };
}

describe('signature pad', () => {
    beforeEach(() => {
        globalThis.window = { devicePixelRatio: 2, addEventListener() {} };
        globalThis.getComputedStyle = () => ({ color: 'black' });
        globalThis.Image = class {};
        globalThis.CustomEvent = class {
            constructor(type) {
                this.type = type;
            }
        };
    });

    afterEach(() => {
        delete globalThis.window;
        delete globalThis.getComputedStyle;
        delete globalThis.Image;
        delete globalThis.CustomEvent;
    });

    it('wires a pad once, shows it and sizes its bitmap for the screen', () => {
        const { canvas, area, control } = pad();
        const page = { querySelectorAll: (selector) => (selector === '[data-signature-pad-control]' ? [control] : []) };

        initSignaturePads(page);
        initSignaturePads(page);

        expect(canvas.listeners.pointerdown).toHaveLength(1);
        expect(area.hidden).toBe(false);
        expect([canvas.width, canvas.height]).toEqual([600, 240]);
    });

    it('clears the drawing and tells the page it changed', () => {
        const { input, clear, control } = pad();
        const page = { querySelectorAll: () => [control] };

        initSignaturePads(page);
        clear.listeners.click[0]();

        expect(input.value).toBe('');
        expect(control.events).toEqual(['signature:change']);
    });

    it('leaves a read-only pad alone', () => {
        const { control, area } = pad();
        control.dataset.readonly = 'true';

        expect(attachSignaturePad(control)).toBe(false);
        expect(area.hidden).toBe(true);
    });
});
