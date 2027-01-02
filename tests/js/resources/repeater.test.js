// @vitest-environment jsdom
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';

// The shared repeater of the Resources module (resource "crestapps-repeater"): Add and Remove buttons for the rows of
// a list edited in a form, bound through the ".Index" hidden field.
let repeater;

beforeAll(async () => {
    await import('../../../src/Modules/CrestApps.OrchardCore.Resources/Assets/js/repeater.js');
    repeater = window.crestAppsRepeater;
});

const tableEditor = (rows = '') => `
    <div data-repeater id="editor">
        <div data-repeater-table ${rows ? '' : 'hidden'}>
            <table><tbody data-repeater-rows>${rows}</tbody></table>
        </div>
        <p data-repeater-empty ${rows ? 'hidden' : ''}>No rates yet.</p>
        <template data-repeater-template>
            <tr data-repeater-row>
                <td>
                    <input type="hidden" name="Rates.Index" value="__KEY__" />
                    <input name="Rates[__KEY__].Rate" />
                </td>
                <td><button type="button" data-repeater-remove>Remove</button></td>
            </tr>
        </template>
        <button type="button" data-repeater-add>Add Rate</button>
    </div>`;

const savedRow = (key) => `
    <tr data-repeater-row>
        <td><input type="hidden" name="Rates.Index" value="${key}" /><input name="Rates[${key}].Rate" value="1" /></td>
        <td><button type="button" data-repeater-remove>Remove</button></td>
    </tr>`;

const editor = () => document.getElementById('editor');
const rows = (container = editor()) => container.querySelector('[data-repeater-rows]').querySelectorAll(':scope > [data-repeater-row]');
const click = (element) => element.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true }));

const render = (html) => {
    document.body.innerHTML = html;
    repeater.init();
};

beforeEach(() => {
    document.body.innerHTML = '';
});

describe('add', () => {
    it('adds a row from the template with a key of its own in every name', () => {
        render(tableEditor());

        click(editor().querySelector('[data-repeater-add]'));
        click(editor().querySelector('[data-repeater-add]'));

        const added = rows();
        const keys = [...added].map((row) => row.querySelector('input[type=hidden]').value);

        expect(added).toHaveLength(2);
        expect(new Set(keys).size).toBe(2);
        keys.forEach((key, index) => {
            expect(key).not.toContain('__KEY__');
            expect(added[index].querySelector('input:not([type=hidden])').name).toBe(`Rates[${key}].Rate`);
        });
    });

    it('focuses the first field of the new row', () => {
        render(tableEditor());

        click(editor().querySelector('[data-repeater-add]'));

        expect(document.activeElement).toBe(rows()[0].querySelector('input[name$=".Rate"]'));
    });

    it('tells the page about the new row', () => {
        render(tableEditor());
        let added = null;
        editor().addEventListener('crestapps:repeater-added', (event) => { added = event.detail.row; });

        click(editor().querySelector('[data-repeater-add]'));

        expect(added).toBe(rows()[0]);
    });

    it('adds rows to a list of cards as well as to a table body', () => {
        render(`
            <div data-repeater id="editor">
                <div data-repeater-rows></div>
                <template data-repeater-template>
                    <div class="card" data-repeater-row><input type="hidden" name="Skills.Index" value="__KEY__" /></div>
                </template>
                <button type="button" data-repeater-add>Add Skill</button>
            </div>`);

        click(editor().querySelector('[data-repeater-add]'));

        expect(rows()).toHaveLength(1);
        expect(rows()[0].classList.contains('card')).toBe(true);
    });
});

describe('the pickers of a new row', () => {
    const pickerEditor = `
        <div data-repeater id="editor">
            <div data-repeater-rows>
                <div data-repeater-row><select class="selectpicker" id="saved"></select></div>
            </div>
            <template data-repeater-template>
                <div data-repeater-row>
                    <select class="selectpicker" data-kind="list"></select>
                    <select class="selectpicker" data-item-selector data-kind="record"></select>
                    <template data-repeater-template><select class="selectpicker" data-kind="nested"></select></template>
                </div>
            </template>
            <button type="button" data-repeater-add>Add Rule</button>
        </div>`;

    afterEach(() => {
        delete window.CrestAppsItemSelector;
        delete window.Selectpicker;
    });

    it('start before the page hears about the row, each kind with its own script', () => {
        window.CrestAppsItemSelector = { initAll: vi.fn() };
        window.Selectpicker = { getOrCreateInstance: vi.fn() };
        render(pickerEditor);
        let startedBefore = 0;
        editor().addEventListener('crestapps:repeater-added', () => {
            startedBefore = window.Selectpicker.getOrCreateInstance.mock.calls.length;
        });

        click(editor().querySelector('[data-repeater-add]'));

        const row = rows()[1];

        expect(window.CrestAppsItemSelector.initAll.mock.calls).toEqual([[row]]);
        expect(window.Selectpicker.getOrCreateInstance.mock.calls).toEqual([[row.querySelector('[data-kind="list"]')]]);
        expect(startedBefore).toBe(1);
    });

    it('are left alone on a page that loads no picker script', () => {
        render(pickerEditor);

        click(editor().querySelector('[data-repeater-add]'));

        expect(rows()).toHaveLength(2);
    });
});

describe('remove', () => {
    it('removes the row of the button, leaving the others and their keys', () => {
        render(tableEditor(savedRow('0') + savedRow('1') + savedRow('2')));

        click(rows()[1].querySelector('[data-repeater-remove]'));

        expect([...rows()].map((row) => row.querySelector('input[type=hidden]').value)).toEqual(['0', '2']);
    });
});

describe('empty state', () => {
    it('shows the table while there are rows and the empty text while there are none', () => {
        render(tableEditor());
        const table = editor().querySelector('[data-repeater-table]');
        const empty = editor().querySelector('[data-repeater-empty]');

        click(editor().querySelector('[data-repeater-add]'));

        expect(table.hidden).toBe(false);
        expect(empty.hidden).toBe(true);

        click(rows()[0].querySelector('[data-repeater-remove]'));

        expect(table.hidden).toBe(true);
        expect(empty.hidden).toBe(false);
    });
});

describe('binding', () => {
    it('binds a repeater once, however many times the page initializes it', () => {
        render(tableEditor());
        repeater.init();
        repeater.init(editor());

        click(editor().querySelector('[data-repeater-add]'));

        expect(rows()).toHaveLength(1);
    });

    it('leaves a repeater nested in a row to itself', () => {
        render(`
            <div data-repeater id="editor">
                <div data-repeater-rows>
                    <div data-repeater-row>
                        <div data-repeater id="inner">
                            <div data-repeater-rows></div>
                            <template data-repeater-template><div data-repeater-row><button type="button" data-repeater-remove>Remove</button></div></template>
                            <button type="button" data-repeater-add>Add Inner</button>
                        </div>
                    </div>
                </div>
                <template data-repeater-template><div data-repeater-row></div></template>
                <button type="button" data-repeater-add>Add Outer</button>
            </div>`);
        const inner = document.getElementById('inner');

        click(inner.querySelector('[data-repeater-add]'));

        expect(rows(inner)).toHaveLength(1);
        expect(rows()).toHaveLength(1);

        click(rows(inner)[0].querySelector('[data-repeater-remove]'));

        expect(rows(inner)).toHaveLength(0);
        expect(rows()).toHaveLength(1);
    });
});

describe('title source', () => {
    it('names a row after the option chosen in its title source', () => {
        render(`
            <div data-repeater id="editor">
                <div data-repeater-rows>
                    <div data-repeater-row>
                        <span data-repeater-title data-repeater-title-empty="Select a skill">Select a skill</span>
                        <select data-repeater-title-source><option value="">Select a skill</option><option value="s1">Spanish</option></select>
                    </div>
                </div>
            </div>`);
        const select = editor().querySelector('select');
        const title = editor().querySelector('[data-repeater-title]');

        select.value = 's1';
        select.dispatchEvent(new Event('change', { bubbles: true }));

        expect(title.textContent).toBe('Spanish');

        select.value = '';
        select.dispatchEvent(new Event('change', { bubbles: true }));

        expect(title.textContent).toBe('Select a skill');
    });
});

describe('a limited list', () => {
    it('hides Add while it has as many rows as it may, and shows it again after a row is removed', () => {
        render(tableEditor(savedRow('0')).replace('data-repeater id', 'data-repeater data-repeater-max="2" id'));

        const button = editor().querySelector('[data-repeater-add]');

        expect(button.hidden).toBe(false);
        click(button);
        expect(button.hidden).toBe(true);
        click(rows()[0].querySelector('[data-repeater-remove]'));
        expect(button.hidden).toBe(false);
    });
});

describe('a repeater nested in a new row', () => {
    it('adds rows named after the new outer row, each with a key of its own', () => {
        render(`
            <div data-repeater id="editor">
                <div data-repeater-rows></div>
                <template data-repeater-template>
                    <div data-repeater-row>
                        <input type="hidden" name="Charges.Index" value="__KEY__" />
                        <div data-repeater>
                            <div data-repeater-rows></div>
                            <template data-repeater-template>
                                <div data-repeater-row><input name="Charges[__KEY__].Tiers[__NESTED_KEY__].Price" /></div>
                            </template>
                            <button type="button" data-repeater-add>Add tier</button>
                        </div>
                    </div>
                </template>
                <button type="button" id="add-charge" data-repeater-add>Add charge</button>
            </div>`);

        click(document.getElementById('add-charge'));

        const charge = rows()[0].querySelector('[name="Charges.Index"]').value;
        const addTier = rows()[0].querySelector('[data-repeater-add]');

        click(addTier);
        click(addTier);

        const names = [...rows()[0].querySelectorAll('[name$=".Price"]')].map((field) => field.name);

        expect(names).toHaveLength(2);
        expect(new Set(names).size).toBe(2);
        names.forEach((name) => expect(name).toMatch(new RegExp(`^Charges\\[${charge}\\]\\.Tiers\\[n\\w+\\]\\.Price$`)));
    });
});
