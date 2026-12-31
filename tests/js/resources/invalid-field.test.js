import { afterEach, describe, expect, it, vi } from 'vitest';
import { closedParts, reveal } from '../../../src/Modules/CrestApps.OrchardCore.Resources/Assets/js/invalid-field.js';

/**
 * A minimal element: what the script reads of one.
 * @param {string} tagName The tag.
 * @param {string} classes The classes.
 * @param {any} [parentElement] The parent.
 */
function element(tagName, classes, parentElement = null) {
    const names = new Set(classes.split(' ').filter(Boolean));
    const attributes = new Set();

    return {
        tagName,
        id: `${tagName}-${classes.replace(/ /g, '-')}`,
        parentElement,
        classList: { contains: name => names.has(name) },
        hasAttribute: name => attributes.has(name),
        setAttribute: name => attributes.add(name),
    };
}

afterEach(() => vi.unstubAllGlobals());

describe('a field the browser refuses', () => {
    it('is in the closed tab, panel and details around it, from the outside in', () => {
        const pane = element('DIV', 'tab-pane fade');
        const panel = element('DIV', 'collapse', pane);
        const details = element('DETAILS', '', panel);

        expect(closedParts(element('INPUT', '', details)).map(part => part.kind)).toEqual(['tab', 'collapse', 'details']);
    });

    it('needs nothing opened when it shows', () => {
        const pane = element('DIV', 'tab-pane fade show active');
        const panel = element('DIV', 'collapse show', pane);

        expect(closedParts(element('INPUT', '', panel))).toEqual([]);
        expect(reveal(element('INPUT', '', panel))).toBe(false);
    });

    it('gets its tab opened', () => {
        const show = vi.fn();
        const tab = {};

        vi.stubGlobal('CSS', { escape: value => value });
        vi.stubGlobal('document', { querySelector: vi.fn(() => tab) });
        vi.stubGlobal('bootstrap', { Tab: { getOrCreateInstance: vi.fn(() => ({ show })) } });

        expect(reveal(element('INPUT', '', element('DIV', 'tab-pane fade')))).toBe(true);
        expect(globalThis.bootstrap.Tab.getOrCreateInstance).toHaveBeenCalledWith(tab);
        expect(show).toHaveBeenCalledTimes(1);
    });
});
