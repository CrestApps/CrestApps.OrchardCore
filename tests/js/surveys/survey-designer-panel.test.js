import { describe, expect, it } from 'vitest';
import { shouldClosePanel } from '../../../src/Modules/CrestApps.OrchardCore.Surveys/Assets/js/designer/panel.js';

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
