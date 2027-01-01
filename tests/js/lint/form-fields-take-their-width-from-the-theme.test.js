import { readdirSync, readFileSync } from 'node:fs';
import { join, sep } from 'node:path';
import { describe, expect, it } from 'vitest';
import { exceptionsNotNeeded } from './ratchet-policy.js';

// The admin theme sizes every field from the ocat-* classes: a field fills its column (ocat-end), a short one sits in
// a limited row (ocat-limited-wrapper > ocat-label + ocat-limited), and the "Horizontal form layout" of an admin
// scheme moves the label beside the field through those classes alone. A field that sets its own width or max-width
// in a style attribute ignores the theme, so it renders at a different size from the other fields of the form.
const viewDirectories = [join('src', 'Modules'), join('src', 'Themes')];

// The attributes of a tag. A quoted value may hold a ">", as in a Razor lambda such as @Html.IdFor(m => m.Name).
const tagAttributes = String.raw`(?:[^>"]|"[^"]*")*?`;

// A style attribute that sets a width. A width computed from the model (a progress bar) contains a Razor expression
// and is not a field width.
const inlineWidth = String.raw`(?<![-\w])style="[^"@]*\bwidth\s*:[^"@]*"`;

// A form control, or the input group that holds one, with a width set in its style attribute.
const fieldWithInlineWidth = new RegExp(
    String.raw`<(?:input|select|textarea)\b${tagAttributes}${inlineWidth}`
    + String.raw`|<[a-z]+\b(?=${tagAttributes}\bclass="[^"]*\b(?:input-group|form-control|form-select)\b)${tagAttributes}${inlineWidth}`,
    'g');

// A number or text box that is a table cell's field, sized with w-auto: it takes the browser's default width (about
// 170px) and widens the table, where filling the cell keeps the column as wide as its header.
const tableCellBoxWithAutoWidth = new RegExp(
    String.raw`<td\b${tagAttributes}>\s*<input\b(?![^>]*\btype="(?:checkbox|radio|hidden|date|time|datetime-local|color|range|file)")${tagAttributes}\bclass="[^"]*\bw-auto\b`,
    'g');

// Every opening tag, and the opening and closing tags of the elements that hold ocat rows and their parts.
const openingTag = /<[a-z][\w-]*\b(?:[^>"]|"[^"]*")*>/g;
const containerTag = /<(div|fieldset)\b(?:[^>"]|"[^"]*")*>|<\/(div|fieldset)\s*>/g;

// The parts of an ocat row. Each element carries at most one of them.
const rowParts = ['ocat-wrapper', 'ocat-limited-wrapper', 'ocat-start', 'ocat-end', 'ocat-end-offset', 'ocat-limited'];

// Storefront and respondent views reviewed one by one: they are not admin forms, so the admin theme does not lay them
// out, and the width is part of the control's design there. Each one lists how many such fields it holds, so a new
// field with its own width in the same view still fails.
const reviewedExceptions = new Map([
    ['CrestApps.OrchardCore.Accounts.B2B/Views/BusinessAccount.cshtml', { fields: 1, reason: 'storefront note box beside an approval button' }],
    ['CrestApps.OrchardCore.Carts/Views/AddToCart.cshtml', { fields: 1, reason: 'storefront quantity box beside the Add to cart button' }],
    ['CrestApps.OrchardCore.Carts/Views/Cart.cshtml', { fields: 1, reason: 'storefront quantity box in a cart line' }],
    ['CrestApps.OrchardCore.Carts/Views/GroupedProducts.cshtml', { fields: 1, reason: 'storefront quantity box in a grouped product row' }],
    ['CrestApps.OrchardCore.Fundraising/Views/DonateForm.cshtml', { fields: 1, reason: 'storefront donation amount box' }],
    ['CrestApps.OrchardCore.Surveys/Views/SurveyControl.Respond-Date.cshtml', { fields: 1, reason: 'respondent date answer' }],
    ['CrestApps.OrchardCore.Surveys/Views/SurveyControl.Respond-Number.cshtml', { fields: 1, reason: 'respondent number answer with its unit' }],
]);

function views() {
    return viewDirectories.flatMap(directory => readdirSync(directory, { recursive: true })
        .map(file => String(file))
        .filter(file => file.endsWith('.cshtml') && !file.split(sep).some(part => part === 'bin' || part === 'obj'))
        .map(file => ({ path: join(directory, file), key: file.split(sep).join('/') }))
        .map(({ path, key }) => ({ path, key, text: readFileSync(path, 'utf8') })));
}

function lineOf(text, index) {
    return text.slice(0, index).split('\n').length;
}

// The classes a tag always carries. Classes chosen by a Razor expression, such as
// class="@(isNumber ? "ocat-limited-wrapper" : "ocat-wrapper")", are left out: either choice may be right.
function classesOf(tag) {
    const start = tag.search(/\sclass="/);

    if (start < 0) {
        return [];
    }

    let value = '';
    let depth = 0;

    for (let index = tag.indexOf('"', start) + 1; index < tag.length; index++) {
        const character = tag[index];

        if (depth === 0 && character === '"') {
            break;
        }

        if (character === '@' && tag[index + 1] === '(') {
            depth++;
            index++;
        } else if (depth > 0) {
            depth += character === '(' ? 1 : character === ')' ? -1 : 0;
        } else {
            value += character;
        }
    }

    return value.replace(/@[\w.]+/g, ' ').split(/\s+/).filter(Boolean);
}

function fieldsWithInlineWidth(text) {
    return [...text.matchAll(fieldWithInlineWidth)];
}

describe('form fields', () => {
    const all = views();

    it('are found, so the checks below are not passing on nothing', () => {
        expect(all.filter(({ text }) => text.includes('ocat-limited-wrapper')).length).toBeGreaterThan(100);
    });

    it('take their width from the theme, not from a style attribute', () => {
        // Use the limited row for a short field, let a long one or one in a table cell fill its column, and give a
        // control inside a sentence or an input group Bootstrap's w-auto class.
        const offenders = all.flatMap(({ path, key, text }) => {
            const matches = fieldsWithInlineWidth(text);
            const allowed = reviewedExceptions.get(key)?.fields ?? 0;

            return matches.length > allowed ? matches.map(match => `${path}:${lineOf(text, match.index)}`) : [];
        });

        expect(offenders).toEqual([]);
    });

    it('fill their table cell instead of taking w-auto', () => {
        const offenders = all.flatMap(({ path, text }) => [...text.matchAll(tableCellBoxWithAutoWidth)]
            .map(match => `${path}:${lineOf(text, match.index)}`));

        expect(offenders).toEqual([]);
    });

    it('lists only reviewed exceptions that still exist and still need one', () => {
        const count = key => fieldsWithInlineWidth(all.find(view => view.key === key)?.text ?? '').length;

        expect(exceptionsNotNeeded(reviewedExceptions, 'fields', count, __filename), 'Run ./tests/lower-ratchets.ps1').toEqual([]);
    });

    it('use one ocat row part per element', () => {
        const offenders = all.flatMap(({ path, text }) => [...text.matchAll(openingTag)]
            .filter(match => {
                const classes = classesOf(match[0]);

                return classes.filter(name => rowParts.includes(name)).length > 1
                    || (classes.includes('ocat-limited') && classes.some(name => name === 'form-control' || name === 'form-select'));
            })
            .map(match => `${path}:${lineOf(text, match.index)}`));

        expect(offenders).toEqual([]);
    });

    it('put a limited part in a limited row and a full part in a full row', () => {
        // ocat-limited in an ocat-wrapper, or ocat-end in an ocat-limited-wrapper, gives the field a different width
        // from the rows around it, and in the horizontal layout squeezes a full field into the narrow column.
        const offenders = all.flatMap(({ path, text }) => {
            const found = [];
            const open = [];

            for (const match of text.matchAll(containerTag)) {
                if (match[0].startsWith('</')) {
                    open.pop();
                    continue;
                }

                const classes = classesOf(match[0]);
                const parent = open.at(-1) ?? [];

                if ((classes.includes('ocat-limited') && parent.includes('ocat-wrapper'))
                    || (classes.some(name => name === 'ocat-end' || name === 'ocat-end-offset') && parent.includes('ocat-limited-wrapper'))) {
                    found.push(`${path}:${lineOf(text, match.index)}`);
                }

                open.push(classes);
            }

            return found;
        });

        expect(offenders).toEqual([]);
    });
});
