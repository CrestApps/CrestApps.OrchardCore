import { afterEach, beforeAll, beforeEach, describe, expect, it } from 'vitest';

let culture;

beforeAll(async () => {
    globalThis.window = globalThis;
    await import('../../../src/Modules/CrestApps.OrchardCore.Resources/Assets/js/flatpickr-culture.js');
    culture = globalThis.flatpickrCulture;
});

/**
 * A minimal field: only what the date helper reads and writes.
 */
function field(id, attributes = {}) {
    const values = new Map(Object.entries(attributes));

    return {
        id,
        hasAttribute: (name) => values.has(name),
        getAttribute: (name) => values.get(name) ?? null,
        setAttribute: (name, value) => values.set(name, value),
        addEventListener: (name, handler) => values.set(`on${name}`, handler),
    };
}

// flatpickr hides the field and shows a second box beside it. Without a name of its own, a click on the label does
// nothing, and neither screen readers nor the AI chat know which date the box holds.
describe('the box a date picker shows', () => {
    const previous = { document: globalThis.document, CSS: globalThis.CSS };
    let label;

    beforeEach(() => {
        label = { htmlFor: 'ScheduledAt' };
        globalThis.CSS = { escape: (value) => value };
        globalThis.document = {
            querySelector: (selector) => (selector === `label[for="${label.htmlFor}"]` ? label : null),
        };
    });

    afterEach(() => {
        Object.assign(globalThis, previous);
    });

    it.each([
        ['date', () => culture.createLocalizedDateConfig('M/d/yyyy')],
        ['date and time', () => culture.createLocalizedDateTimeConfig('M/d/yyyy', 'h:mm tt')],
    ])('takes the label of a %s field', (_, createConfig) => {
        const picker = { input: field('ScheduledAt'), altInput: field('') };

        createConfig().onReady([], '', picker);

        expect(picker.altInput.id).toBe('ScheduledAt-shown');
        expect(label.htmlFor).toBe('ScheduledAt-shown');
    });

    it('takes the name a field without a label has for screen readers', () => {
        const picker = { input: field('from', { 'aria-label': 'From' }), altInput: field('') };

        culture.createLocalizedDateConfig('M/d/yyyy').onReady([], '', picker);

        expect(picker.altInput.getAttribute('aria-label')).toBe('From');
        expect(picker.altInput.id).toBe('');
        expect(label.htmlFor).toBe('ScheduledAt');
    });

    it('saves a date a script puts in it, which raises a change and no blur', () => {
        const saved = [];
        const picker = {
            input: { ...field('ScheduledAt'), value: '2026-12-17' },
            altInput: { ...field(''), value: '12/17/2026' },
            config: { altFormat: 'n/j/Y' },
            selectedDates: [new Date(2026, 11, 17)],
            formatDate: () => '12/17/2026',
            setDate: (...args) => saved.push(args),
        };

        culture.createLocalizedDateConfig('M/d/yyyy').onReady([], '', picker);
        picker.altInput.getAttribute('onchange')();
        expect(saved).toEqual([]);

        picker.altInput.value = '12/25/2026';
        picker.altInput.getAttribute('onchange')();
        expect(saved).toEqual([['12/25/2026', true, 'n/j/Y']]);
    });

    it('changes nothing when the picker shows the field itself', () => {
        culture.createLocalizedDateConfig('M/d/yyyy').onReady([], '', { input: field('ScheduledAt'), altInput: undefined });

        expect(label.htmlFor).toBe('ScheduledAt');
    });
});
