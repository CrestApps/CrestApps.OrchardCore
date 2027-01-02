import { readdirSync, readFileSync } from 'node:fs';
import { join, sep } from 'node:path';
import { describe, expect, it } from 'vitest';
import { exceptionsNotNeeded } from './ratchet-policy.js';

// Every field has a name: a label linked to it, or an aria-label for a field whose name the page shows another way, such
// as a table cell under its column header or the second box of an input group. Screen readers read that name, a click on
// a linked label goes to the field, and the AI chat finds the field and tells the user which one it means.
//
// The usual ways a label ends up linked to nothing:
// - the label has no "for", in a row the page repeats or a script adds;
// - the label names the property (asp-for), but the field has an id of its own;
// - the value can't change, and the label points at the hidden field behind the read-only box.
const viewDirectories = [join('src', 'Modules'), join('src', 'Themes')];

// Fields a view can't name by itself. Each one lists how many it holds, so a new one in the same view still fails.
const reviewedExceptions = new Map([
    ['CrestApps.OrchardCore.AI.Prompting/Views/PromptTemplateChatInteractionSelection.Edit.cshtml', { fields: 1, reason: 'reindexCards links the label of a new card' }],
    ['CrestApps.OrchardCore.AI.Prompting/Views/PromptTemplateSelection.Edit.cshtml', { fields: 1, reason: 'reindexCards links the label of a new card' }],
    ['CrestApps.OrchardCore.Approvals/Views/ApprovalPolicyStages.Edit.cshtml', { fields: 4, reason: 'written as C# strings, with their labels' }],
    ['CrestApps.OrchardCore.ContentFields/Views/TaxonomyCascadingPicker.cshtml', { fields: 1, reason: 'the view that shows the picker labels its InputId' }],
    ['CrestApps.OrchardCore.Omnichannel.Managements/Views/CadenceSteps.Edit.cshtml', { fields: 3, reason: 'a template whose labels the script links for each step' }],
    ['CrestApps.OrchardCore.Products/Views/ProductListingPart.Edit.cshtml', { fields: 2, reason: 'invisible check boxes that only keep rows aligned' }],
    ['CrestApps.OrchardCore.Resources/Views/FileDropInput.cshtml', { fields: 1, reason: 'the view that shows the file picker labels its InputId' }],
    ['CrestApps.OrchardCore.Resources/Views/EmailHtmlEditor.cshtml', { fields: 1, reason: 'the view that shows the editor labels its InputId' }],
    ['CrestApps.OrchardCore.Seo/Views/AICrawlerSettingsCrawlers.Edit.cshtml', { fields: 4, reason: 'written as C# strings, with an aria-label each' }],
]);

const reviewedPickers = new Map([
    ['CrestApps.OrchardCore.Approvals/Views/ApproverRuleValue.Edit-Users.cshtml', { pickers: 1, reason: 'the approver kind beside it and its button name it' }],
    ['CrestApps.OrchardCore.ResourcePlanning/Views/ResourcePlanning/Index.cshtml', { pickers: 1, reason: 'one filter per kind of parent posts the same name, so no label can tell them apart; each button names its kind' }],
]);

const fieldTags = new Set(['input', 'select', 'textarea']);
const typesWithoutName = new Set(['hidden', 'submit', 'button', 'reset', 'image']);

function blank(text) {
    return text.replace(/[^\n]/g, ' ');
}

/**
 * Finds where an attribute's value ends. A Razor expression in it may hold quotes of its own, as in title="@T["Name"]".
 */
function endOfValue(text, start, quote) {
    let depth = 0;

    for (let i = start; i < text.length; i++) {
        const character = text[i];

        if (depth > 0) {
            if (character === '"' || character === "'") {
                i = text.indexOf(character, i + 1);

                if (i < 0) {
                    return text.length;
                }
            } else if (character === '(' || character === '[') {
                depth++;
            } else if (character === ')' || character === ']') {
                depth--;
            }
        } else if (character === quote) {
            return i;
        } else if ((character === '(' || character === '[') && /@[\w.()[\]!?]*$/.test(text.slice(start, i))) {
            depth = 1;
        }
    }

    return text.length;
}

/**
 * Reads the tags of a view: their names, attributes and places. Comments are left out.
 */
function readTags(view) {
    const text = view.replace(/@\*[\s\S]*?\*@|<!--[\s\S]*?-->/g, blank);
    const tagStart = /<(\/?)(input|select|textarea|label)\b/gi;
    const tags = [];
    let match;

    while ((match = tagStart.exec(text)) !== null) {
        const attributes = new Map();
        let i = tagStart.lastIndex;

        while (i < text.length && text[i] !== '>') {
            const attribute = /^[a-zA-Z][\w:.-]*/.exec(text.slice(i, i + 80));

            if (!attribute) {
                // A Razor expression between the attributes, such as @(condition ? "checked" : "").
                i = text[i] === '@' && text[i + 1] === '(' ? endOfExpression(text, i + 1) : i + 1;
                continue;
            }

            i += attribute[0].length;

            const value = /^\s*=\s*(["'])/.exec(text.slice(i, i + 20));

            if (value) {
                const start = i + value[0].length;

                i = endOfValue(text, start, value[1]);
                attributes.set(attribute[0].toLowerCase(), text.slice(start, i));
                i++;
            } else {
                attributes.set(attribute[0].toLowerCase(), '');
            }
        }

        const name = match[2].toLowerCase();
        // A label that holds only spaces, such as the &nbsp; that keeps a check box's height, names nothing.
        const isEmpty = name === 'label' && /^>(?:\s|&nbsp;)*<\/label/i.test(text.slice(i, i + 200));

        tags.push({ name, isClosing: match[1] === '/', isEmpty, attributes, index: match.index });
        tagStart.lastIndex = i;
    }

    return tags;
}

function endOfExpression(text, start) {
    let depth = 0;

    for (let i = start; i < text.length; i++) {
        if (text[i] === '"') {
            i = text.indexOf('"', i + 1);

            if (i < 0) {
                return text.length;
            }
        } else if (text[i] === '(') {
            depth++;
        } else if (text[i] === ')' && --depth === 0) {
            return i + 1;
        }
    }

    return text.length;
}

// The id asp-for gives a field, written as @Html.IdFor does, so a label and a field that say it differently still match.
function idOf(attributes, idAttribute) {
    const id = attributes.get(idAttribute);
    const property = attributes.get('asp-for');

    if (id !== undefined) {
        return id
            .replace(/@\(?\s*Html\.IdFor\(\s*\w+\s*=>\s*(?:\w+\.)?((?:[^()]|\([^()]*\))+)\)\s*\)?/g, '{$1}')
            .replace(/\s+/g, '');
    }

    return property === undefined ? null : `{${property.trim().replace(/^@?(?:Model\.)?/, '').replace(/\s+/g, '')}}`;
}

// "Address.City" is the id "Address_City" when the form has no prefix, which is how some labels write it.
function plainId(id) {
    return id.replace(/^\{(.+)\}$/, '$1').replace(/[.[\]]/g, '_');
}

function unnamedFields(view) {
    const tags = readTags(view);
    const linked = new Set();
    const unnamed = [];
    let openLabels = 0;

    for (const { name, isClosing, isEmpty, attributes } of tags) {
        const target = name === 'label' && !isClosing && !isEmpty ? idOf(attributes, 'for') : null;

        if (target) {
            linked.add(target);
        }
    }

    for (const { name, isClosing, attributes, index } of tags) {
        if (name === 'label') {
            openLabels += isClosing ? -1 : 1;
            continue;
        }

        if (isClosing || !fieldTags.has(name) || attributes.has('hidden') && !attributes.get('hidden')) {
            continue;
        }

        const type = name === 'input' ? (attributes.get('type') ?? 'text').replace(/\\?"/g, '') : name;
        const id = idOf(attributes, 'id');

        // A search box over a list is named by its placeholder, as on Orchard Core's own lists.
        if (typesWithoutName.has(type) || (type === 'search' && attributes.get('placeholder'))) {
            continue;
        }

        // A file input nobody sees, which a button with a text of its own opens.
        if (type === 'file' && /(^|\s)d-none(\s|$)/.test(attributes.get('class') ?? '')) {
            continue;
        }

        if (openLabels > 0 || ['aria-label', 'aria-labelledby', 'title'].some((attribute) => attributes.get(attribute)?.trim())) {
            continue;
        }

        if (id !== null && (linked.has(id) || (id.startsWith('{') && linked.has(plainId(id))))) {
            continue;
        }

        unnamed.push(view.slice(0, index).split('\n').length);
    }

    return unnamed;
}

// The same id, written by the label in an attribute and by the picker in C#. Html.GenerateIdFromName(name) is the id a
// picker makes of the name it posts, as a repeated row writes it.
function pickerId(expression) {
    return expression
        .replace(/Html\.GenerateIdFromName\(((?:[^()]|\([^()]*\))+)\)/g, '$1')
        .replace(/Html\.(?:IdFor|NameFor)\(\s*\w+\s*=>\s*(?:\w+\.)?([^()]+)\)/g, '$1')
        .replace(/\.To(?:String|LowerInvariant)\(\)/g, '')
        .replace(/[@(){}$"+\s]/g, '')
        .replace(/[.[\]]/g, '_');
}

/**
 * Finds the pickers (people, teams, records...) no label points to. They take the id of the field they post, as asp-for
 * does, and a picker without a label on the page takes its name as "label".
 */
function unnamedPickers(view) {
    const labels = new Set(readTags(view)
        .filter(({ name, isClosing, isEmpty }) => name === 'label' && !isClosing && !isEmpty)
        .map(({ attributes }) => attributes.get('for') ?? attributes.get('asp-for'))
        .filter(Boolean)
        .map(pickerId));
    const unnamed = [];

    for (const match of view.matchAll(/Component\.InvokeAsync\("(?!DateRangePicker)\w*(?:Picker|Selector)",\s*new\s*\{/g)) {
        const settings = view.slice(match.index + match[0].length, view.indexOf('})', match.index));
        const value = (name) => new RegExp(`(?:^|[\\s,])${name}\\s*=\\s*(.+?)(?:,\\s|,?$)`, 'm').exec(settings)?.[1];
        const id = value('id') ?? value('name');

        if (value('label') === undefined && !labels.has(pickerId(id))) {
            unnamed.push(view.slice(0, match.index).split('\n').length);
        }
    }

    return unnamed;
}

function views() {
    return viewDirectories.flatMap((directory) => readdirSync(directory, { recursive: true })
        .map((file) => String(file))
        .filter((file) => file.endsWith('.cshtml') && !file.split(sep).some((part) => part === 'bin' || part === 'obj'))
        .map((file) => ({ key: file.split(sep).join('/'), text: readFileSync(join(directory, file), 'utf8') })));
}

describe('form fields', () => {
    it.each([
        ['a label without "for"', '<label class="form-label">@T["Name"]</label><input name="@Html.NameFor(m => m.Name)" />'],
        ['a label that names the property of a field with its own id', '<label asp-for="Mode">@T["Mode"]</label><select asp-for="Mode" id="mode-picker"></select>'],
        ['a label that points at the hidden field', '<label asp-for="Name">@T["Name"]</label><input value="@Model.Name" readonly /><input asp-for="Name" type="hidden" />'],
        ['an empty label', '<input type="checkbox" id="row-@id" name="ids" /><label for="row-@id">&nbsp;</label>'],
        ['only a placeholder', '<input asp-for="Amount" type="number" placeholder="@T["Such as 5"]" />'],
    ])('finds a field with %s', (_, view) => {
        expect(unnamedFields(view)).toHaveLength(1);
    });

    it.each([
        ['a label for its property', '<label asp-for="Rows[i].Name">@T["Name"]</label><input asp-for="Rows[i].Name" class="@(Model.IsNew ? "a > b" : null)" />'],
        ['a label for its id', '<label for="@Html.IdFor(m => m.Rows[i].Name)">@T["Name"]</label><input id="@Html.IdFor(m => m.Rows[i].Name)" @(Model.IsNew ? "checked" : "") />'],
        ['a label around it', '<label><input type="checkbox" asp-for="IsOn" /> @T["On"]</label>'],
        ['an aria-label', '<td><input asp-for="Rows[i].Rate" aria-label="@T["Rate"]" /></td>'],
    ])('accepts a field with %s', (_, view) => {
        expect(unnamedFields(view)).toEqual([]);
    });

    it('finds a picker no label points to', () => {
        const picker = '@await Component.InvokeAsync("UserPicker", new { name = Html.NameFor(m => m.OwnerId).ToString(), multiple = false })';

        expect(unnamedPickers(`<label class="ocat-label">@T["Owner"]</label>${picker}`)).toEqual([1]);
        expect(unnamedPickers(`<label asp-for="OwnerId" class="ocat-label">@T["Owner"]</label>${picker}`)).toEqual([]);

        const rowPicker = '@await Component.InvokeAsync("TeamPicker", new { name = name + "TeamId" })';

        expect(unnamedPickers(`<label for="@(id)TeamId" class="ocat-label">@T["Team"]</label>${rowPicker}`)).toEqual([1]);
        expect(unnamedPickers(`<label for="@Html.GenerateIdFromName(name + "TeamId")" class="ocat-label">@T["Team"]</label>${rowPicker}`)).toEqual([]);
    });

    it('have a label on every picker', () => {
        const offenders = [];
        const counts = new Map();

        for (const { key, text } of views()) {
            const lines = key.includes('/Components/') ? [] : unnamedPickers(text);

            counts.set(key, lines.length);

            if (lines.length > (reviewedPickers.get(key)?.pickers ?? 0)) {
                offenders.push(`${key}: line ${lines.join(', ')}`);
            }
        }

        expect(offenders).toEqual([]);
        expect(exceptionsNotNeeded(reviewedPickers, 'pickers', key => counts.get(key) ?? 0, __filename), 'Run ./tests/lower-ratchets.ps1').toEqual([]);
    }, 120000);

    it('take the id of the field in every shared picker', () => {
        // PickerIdTests checks the id itself; this checks that the view gives it to the box, or to the selector it uses.
        const pickers = views().filter(({ key }) => /\/Components\/(?!DateRangePicker)\w*(?:Picker|Selector)\/Default\.cshtml$/.test(key));

        expect(pickers.length).toBeGreaterThan(0);
        expect(pickers.filter(({ text }) => !/<select id="@Model\.Id"|\bid = Model\.Id,/.test(text)).map(({ key }) => key)).toEqual([]);
    }, 120000);

    it('have a label in every view', () => {
        const offenders = [];
        const counts = new Map();

        for (const { key, text } of views()) {
            const lines = unnamedFields(text);

            counts.set(key, lines.length);

            if (lines.length > (reviewedExceptions.get(key)?.fields ?? 0)) {
                offenders.push(`${key}: line ${lines.join(', ')}`);
            }
        }

        expect(offenders).toEqual([]);
        expect(exceptionsNotNeeded(reviewedExceptions, 'fields', key => counts.get(key) ?? 0, __filename), 'Run ./tests/lower-ratchets.ps1').toEqual([]);
    }, 120000);
});
