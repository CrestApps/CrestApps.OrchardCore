import { readdirSync, readFileSync } from 'node:fs';
import { join, sep } from 'node:path';
import { describe, expect, it } from 'vitest';

// The admin theme sizes every field from the ocat-* classes: a field fills its column (ocat-end), a short one sits in
// a limited row (ocat-limited-wrapper > ocat-label + ocat-limited), and the "Horizontal form layout" of an admin
// scheme moves the label beside the field through those classes alone. A field that sets its own width or max-width
// in a style attribute ignores the theme, so it renders at a different size from the other fields of the form.
const viewDirectories = [join('src', 'Modules'), join('src', 'Themes')];

// A form control, or the input group that holds one, with a width set in its style attribute. A width computed from
// the model (a progress bar) contains a Razor expression and is not a field width.
const fieldWithInlineWidth = /<(?:input|select|textarea)\b[^>]*?(?<![-\w])style="[^"@]*\bwidth\s*:[^"@]*"|<[a-z]+\b(?=[^>]*\bclass="[^"]*\b(?:input-group|form-control|form-select)\b)[^>]*?(?<![-\w])style="[^"@]*\bwidth\s*:[^"@]*"/g;

// Classes that only make sense in an ocat row of their own. On the same element as another row part they leave the
// field out of the label's grid in the horizontal layout.
const mixedRowParts = /class="[^"]*\bocat-end\b[^"]*\bocat-limited-wrapper\b[^"]*"|class="[^"]*\bocat-limited-wrapper\b[^"]*\bocat-end\b(?!-)[^"]*"|class="[^"]*\bform-(?:control|select)\b[^"]*\bocat-limited\b(?!-)[^"]*"/g;

// Storefront and respondent views reviewed one by one: they are not admin forms, so the admin theme does not lay them
// out, and the width is part of the control's design there.
const reviewedExceptions = new Map([
    ['CrestApps.OrchardCore.Accounts.B2B/Views/BusinessAccount.cshtml', 'storefront note box beside an approval button'],
    ['CrestApps.OrchardCore.Carts/Views/AddToCart.cshtml', 'storefront quantity box beside the Add to cart button'],
    ['CrestApps.OrchardCore.Carts/Views/Cart.cshtml', 'storefront quantity box in a cart line'],
    ['CrestApps.OrchardCore.Carts/Views/GroupedProducts.cshtml', 'storefront quantity box in a grouped product row'],
    ['CrestApps.OrchardCore.Fundraising/Views/DonateForm.cshtml', 'storefront donation amount box'],
    ['CrestApps.OrchardCore.Surveys/Views/SurveyControl.Respond-Date.cshtml', 'respondent date answer'],
    ['CrestApps.OrchardCore.Surveys/Views/SurveyControl.Respond-Number.cshtml', 'respondent number answer with its unit'],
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

describe('form fields', () => {
    const all = views();

    it('are found, so the checks below are not passing on nothing', () => {
        expect(all.filter(({ text }) => text.includes('ocat-limited-wrapper')).length).toBeGreaterThan(100);
    });

    it('take their width from the theme, not from a style attribute', () => {
        // Use the limited row for a short field, let a long one fill its column, and give a control inside a sentence,
        // an input group or a table cell Bootstrap's w-auto class.
        const offenders = all
            .filter(({ key }) => !reviewedExceptions.has(key))
            .flatMap(({ path, text }) => [...text.matchAll(fieldWithInlineWidth)].map(match => `${path}:${lineOf(text, match.index)}`));

        expect(offenders).toEqual([]);
    });

    it('lists only reviewed exceptions that still exist and still need one', () => {
        const stale = [...reviewedExceptions.keys()].filter(key => {
            const view = all.find(candidate => candidate.key === key);

            return !view || ![...view.text.matchAll(fieldWithInlineWidth)].length;
        });

        expect(stale).toEqual([]);
    });

    it('use one ocat row part per element', () => {
        const offenders = all.flatMap(({ path, text }) => [...text.matchAll(mixedRowParts)]
            .map(match => `${path}:${lineOf(text, match.index)}`));

        expect(offenders).toEqual([]);
    });
});
