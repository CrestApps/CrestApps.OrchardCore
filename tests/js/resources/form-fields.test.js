import { JSDOM } from 'jsdom';
import { describe, expect, it, vi } from 'vitest';

import { bindOutsideFields, bindShownFields, bindTechnicalNames } from '../../../src/Modules/CrestApps.OrchardCore.Resources/Assets/js/browser/fields.js';

const page = html => new JSDOM(html).window.document;

describe('fields shown for an option', () => {
    it('follow the chosen option of their own select', () => {
        const document = page(`
            <select id="kind" data-shows><option>Customer<option>Item</select>
            <div id="customer" data-shown-by="kind" data-shown-for="Customer"></div>
            <div id="both" data-shown-by="kind" data-shown-for="Item Customer"></div>
            <div id="item" data-shown-by="kind" data-shown-for="Item"></div>
            <div id="other" data-shown-by="else" data-shown-for="Item"></div>`);
        const hidden = () => ['customer', 'both', 'item', 'other'].filter(id => document.getElementById(id).hidden);

        bindShownFields(document);
        expect(hidden()).toEqual(['item']);

        const kind = document.getElementById('kind');

        kind.value = 'Item';
        kind.dispatchEvent(new document.defaultView.Event('change', { bubbles: true }));
        expect(hidden()).toEqual(['customer']);
    });
});

describe('fields of a form they are not in', () => {
    it('join it, also one added later, and leave the fields of another form alone', () => {
        const document = page(`
            <form id="save"></form>
            <div data-fields-of="save"><input name="type"><form id="own"><input name="note"></form></div>`);

        bindOutsideFields(document);
        expect(document.querySelector('[name=type]').form.id).toBe('save');
        expect(document.querySelector('[name=note]').form.id).toBe('own');

        document.querySelector('[data-fields-of]').insertAdjacentHTML('beforeend', '<input name="late">');
        document.getElementById('save').dispatchEvent(new document.defaultView.Event('submit', { bubbles: true, cancelable: true }));
        expect(document.querySelector('[name=late]').form.id).toBe('save');
    });
});

describe('a technical name', () => {
    it('is filled from its title, and nothing fails without the generator', () => {
        const document = page('<input id="Title"><input id="Name" data-technical-name-of="Title">');

        expect(() => bindTechnicalNames(document)).not.toThrow();

        document.defaultView.initAutoGenerateTechnicalName = vi.fn();
        bindTechnicalNames(document);
        expect(document.defaultView.initAutoGenerateTechnicalName).toHaveBeenCalledWith('Title', 'Name');
    });
});
