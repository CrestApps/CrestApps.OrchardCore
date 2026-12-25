import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';

const source = readFileSync(new URL('../../../src/Modules/CrestApps.OrchardCore.Resources/Assets/js/list-management-ui.js', import.meta.url), 'utf8');

describe('bulk actions', () => {
    it('run from the same number of checked rows that shows them', () => {
        // A list that sets data-minimum-selection="1" shows its actions for one row; a click must then run them too.
        expect(source).toContain('checkedCheckboxes.length < options.minimumSelection');
        expect(source).not.toContain('checkedCheckboxes.length <= 1');
    });

    it('ask for their words in the list prompt dialog before running, instead of the confirmation', () => {
        // A bulk action named by a [data-list-action-prompt] dialog (a reason, a payment reference) opens it; the
        // generic "Are you sure" confirmation is for the others.
        const click = source.slice(source.indexOf('const actionData = Object.assign({}, item.dataset);'));
        const prompt = click.indexOf('findActionPrompt(root, actionData.action)');
        const confirm = click.indexOf('confirmDialog(');

        expect(prompt).toBeGreaterThan(-1);
        expect(confirm).toBeGreaterThan(prompt);
        expect(click.slice(prompt, confirm)).toContain('return;');
    });

    it('find the dialog by any of the space-separated actions it serves', () => {
        expect(source).toMatch(/getAttribute\('data-list-action-prompt'\)[^;]*split\(\/\\s\+\/\)\.includes\(action\)/);
    });

    it('run only once the dialog fields are valid', () => {
        const ok = source.slice(source.indexOf('ok.onclick'), source.indexOf('showPrompt(prompt);'));

        expect(ok).toContain('checkValidity()');
        expect(ok.indexOf('reportValidity()')).toBeLessThan(ok.indexOf('run();'));
    });
});

describe('row actions', () => {
    it('open the same dialog for a row button with data-list-prompt, then submit through that button', () => {
        expect(source).toContain("getElements(root, '[data-list-prompt]')");
        expect(source).toContain('form.requestSubmit(button)');
        expect(source).toMatch(/initializeRowPrompts\(scopedRoot\)/);
    });
});
