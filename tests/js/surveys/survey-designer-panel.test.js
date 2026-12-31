import { JSDOM } from 'jsdom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { formValues, shouldClosePanel } from '../../../src/Modules/CrestApps.OrchardCore.Surveys/Assets/js/designer/panel.js';

// Deleting an item in the outline closes the editor panel only when the delete went through and took the open item
// with it, so unsaved edits of another question or page are never dropped.
describe('shouldClosePanel', () => {
    const outline = (ids) => (kind, id) => ids.includes(`${kind}:${id}`);

    it('closes the panel when the open question was deleted', () => {
        expect(shouldClosePanel(true, { kind: 'question', id: 'q1' }, outline(['page:p1', 'question:q2']))).toBe(true);
    });

    it('closes the panel when the page holding the open question was deleted', () => {
        expect(shouldClosePanel(true, { kind: 'question', id: 'q1' }, outline(['page:p2']))).toBe(true);
    });

    it('keeps the panel when another item was deleted', () => {
        expect(shouldClosePanel(true, { kind: 'question', id: 'q1' }, outline(['page:p1', 'question:q1']))).toBe(false);
        expect(shouldClosePanel(true, { kind: 'page', id: 'p1' }, outline(['page:p1']))).toBe(false);
    });

    it('keeps the panel when the delete failed', () => {
        expect(shouldClosePanel(false, { kind: 'question', id: 'q1' }, outline([]))).toBe(false);
    });

    it('has nothing to close when no item is open', () => {
        expect(shouldClosePanel(true, null, outline([]))).toBe(false);
    });
});

// The designer reads a form when it opens and again before it is left: any difference is an unsaved edit.
describe('formValues', () => {
    let page;

    beforeEach(() => {
        page = new JSDOM('<form><input name="Quotas[0].Limit" type="number" value="40"><input name="draftVersion" value="1"></form>');
        vi.stubGlobal('FormData', page.window.FormData);
    });

    afterEach(() => {
        vi.unstubAllGlobals();
        page.window.close();
    });

    const form = () => page.window.document.querySelector('form');

    it('changes with the value of a field', () => {
        const element = form();
        const before = formValues(element);

        element.elements[0].value = '50';

        expect(formValues(element)).not.toBe(before);
    });

    it('stays the same when only the page itself changed the form', () => {
        const element = form();
        const before = formValues(element);

        // A save returns a new draft version, and the script that names the number fields starts after the designer.
        element.elements[1].value = '2';
        element.insertAdjacentHTML('beforeend', '<input type="hidden" name="__Invariant" value="Quotas[0].Limit">');

        expect(formValues(element)).toBe(before);
    });
});
