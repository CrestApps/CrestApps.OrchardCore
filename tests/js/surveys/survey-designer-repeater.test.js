import { describe, expect, it } from 'vitest';
import { newRowId } from '../../../src/Modules/CrestApps.OrchardCore.Surveys/Assets/js/designer/repeater.js';

// A new row of a list that other inputs refer to before it is saved (the default ending's radio) gets its id in the
// browser, in the server's id format.
describe('newRowId', () => {
    it('makes 26 lowercase letters and digits, new each time', () => {
        const ids = new Set(Array.from({ length: 50 }, () => newRowId()));

        expect(ids.size).toBe(50);
        ids.forEach(id => expect(id).toMatch(/^[a-z0-9]{26}$/));
    });
});
