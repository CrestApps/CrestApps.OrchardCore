import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { initConstantSums } from '../../../src/Modules/CrestApps.OrchardCore.Surveys/Assets/js/controls/constant-sum.js';
import { initRanking } from '../../../src/Modules/CrestApps.OrchardCore.Surveys/Assets/js/controls/ranking.js';
import { bitmapSize, initSignatures } from '../../../src/Modules/CrestApps.OrchardCore.Surveys/Assets/js/controls/signature.js';
import { initSliders } from '../../../src/Modules/CrestApps.OrchardCore.Surveys/Assets/js/controls/slider.js';

// The runner's page-loaded event and DOMContentLoaded both initialize the controls of a page, so each control must
// wire its listeners once: a ranking wired twice moves an item two places per click.

/**
 * A stand-in for an element: it records the listeners added to it and answers the selectors it was given.
 */
function element({ dataset = {}, one = {}, all = {}, extra = {} } = {}) {
    const listeners = [];

    return {
        dataset,
        hidden: false,
        listeners,
        addEventListener: (type) => listeners.push(type),
        querySelector: (selector) => one[selector] ?? null,
        querySelectorAll: (selector) => all[selector] ?? [],
        ...extra,
    };
}

const root = (selector, control) => ({ querySelectorAll: (asked) => (asked === selector ? [control] : []) });

describe('control scripts', () => {
    beforeEach(() => {
        globalThis.window = { devicePixelRatio: 1, addEventListener() {} };
        globalThis.getComputedStyle = () => ({ color: 'black' });
    });

    afterEach(() => {
        delete globalThis.window;
        delete globalThis.getComputedStyle;
        delete globalThis.ResizeObserver;
    });

    it('wire a ranking list once however often they run', () => {
        const list = element();
        const control = element({ dataset: { readonly: 'false' }, one: { '[data-ranking-list]': list, '[data-ranking-selects]': element() } });
        const page = root('[data-survey-ranking]', control);

        initRanking(page);
        initRanking(page);

        expect(list.listeners.filter((type) => type === 'click')).toHaveLength(1);
    });

    it('wire a slider once', () => {
        const range = element();
        const control = element({ one: { 'input[type="range"]': range } });
        const page = root('[data-survey-slider]', control);

        initSliders(page);
        initSliders(page);

        expect(range.listeners.filter((type) => type === 'change')).toHaveLength(1);
    });

    it('wire a constant sum once', () => {
        const input = element();
        const control = element({ dataset: { total: '100' }, all: { 'input[type="number"]': [input] } });
        const page = root('[data-survey-constant-sum]', control);

        initConstantSums(page);
        initConstantSums(page);

        expect(input.listeners.filter((type) => type === 'input')).toHaveLength(1);
    });

    it('wire a signature pad once', () => {
        const context = { scale() {}, setTransform() {}, clearRect() {}, drawImage() {} };
        const canvas = element({ extra: { clientWidth: 300, clientHeight: 120, width: 0, height: 0, getContext: () => context } });
        const control = element({
            dataset: { readonly: 'false' },
            one: { canvas, 'input[type="hidden"]': element({ extra: { value: '' } }), '[data-signature-pad]': element() },
        });
        const page = root('[data-survey-signature]', control);

        initSignatures(page);
        initSignatures(page);

        expect(canvas.listeners.filter((type) => type === 'pointerdown')).toHaveLength(1);
    });

    it('resize a signature pad when it is shown or the page is resized', () => {
        const observed = [];
        globalThis.ResizeObserver = class {
            constructor(callback) {
                this.callback = callback;
            }

            observe(target) {
                observed.push({ target, callback: this.callback });
            }
        };

        const context = { scale() {}, setTransform() {}, clearRect() {}, drawImage() {} };
        const canvas = element({ extra: { clientWidth: 0, clientHeight: 0, width: 0, height: 0, getContext: () => context } });
        const control = element({
            dataset: { readonly: 'false' },
            one: { canvas, 'input[type="hidden"]': element({ extra: { value: '' } }), '[data-signature-pad]': element() },
        });

        initSignatures(root('[data-survey-signature]', control));

        // Hidden at load: nothing to draw on yet. Shown later: the bitmap follows the size it shows at.
        expect(observed.map((item) => item.target)).toEqual([canvas]);
        canvas.clientWidth = 320;
        canvas.clientHeight = 100;
        observed[0].callback();

        expect([canvas.width, canvas.height]).toEqual([320, 100]);
    });
});

describe('bitmapSize', () => {
    it('sizes the bitmap for the screen density, and gives nothing for a hidden canvas', () => {
        expect(bitmapSize(300, 120, 2)).toEqual({ width: 600, height: 240 });
        expect(bitmapSize(300.4, 120, 1.5)).toEqual({ width: 451, height: 180 });
        expect(bitmapSize(0, 120, 2)).toBeNull();
    });
});
