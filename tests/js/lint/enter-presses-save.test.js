import { readdirSync, readFileSync } from 'node:fs';
import { join, sep } from 'node:path';
import { describe, expect, it } from 'vitest';

// Enter in a one-line field presses the first submit button that belongs to the field's form, in page order. In an
// editor that must be Save, but a card's own button ("New secret", "Send again", "Test the connection") comes before it.
// Enter then replaced a webhook's secret, paid a garnishment again or showed a full tax ID, and saved nothing.
//
// Such a button submits an empty form of its own instead: form="its-id" on the button, and
// <form method="post" id="its-id" class="no-multisubmit"></form> after the editor's form. When the page belongs to
// another module (site settings, a mailing list's provider card), the view puts that form in the layout's Footer zone.
const modulesDirectory = join('src', 'Modules');

// Views whose button still belongs to the editor's form.
const reviewedExceptions = new Set([
    // Pull request #1806 gives these two their own form. Remove both lines once it is on main.
    'CrestApps.OrchardCore.AgenticCommerce/Views/AgentPlatformFieldsSignIn.Edit.cshtml',
    'CrestApps.OrchardCore.AgenticCommerce/Views/AgentPlatformFieldsPayments.Edit.cshtml',
    // The page is Orchard Core's content editor, where "Unpublish" comes before "Save draft" and "Publish". Without
    // "Create quote" before it, Enter on a published opportunity would unpublish it. Give the button its own form, and
    // remove this line, once Enter saves or publishes in Orchard Core's content editor.
    'CrestApps.OrchardCore.Omnichannel.Managements/Views/OpportunityQuotes.Edit.cshtml',
]);

const oneLineTypes = /\stype="(?:text|search|email|url|tel|number|password|date|datetime-local|time|month|week)"/;

function views() {
    return readdirSync(modulesDirectory, { recursive: true })
        .map(file => String(file))
        .filter(file => file.endsWith('.cshtml') && !file.split(sep).some(part => part === 'bin' || part === 'obj'))
        .map(file => ({ name: file.split(sep).join('/'), text: readFileSync(join(modulesDirectory, file), 'utf8') }));
}

// The opening tags of some markup. A '>' inside a quoted attribute value (a lambda in a Razor expression) ends none.
function* tags(text, name) {
    for (const start of text.matchAll(new RegExp(`<${name}\\b`, 'g'))) {
        let quoted = false;

        for (let index = start.index + start[0].length; index < text.length; index++) {
            const character = text[index];

            if (character === '"') {
                quoted = !quoted;
            } else if (character === '>' && !quoted && text[index - 1] !== '=') {
                yield { tag: text.slice(start.index, index + 1), index: start.index, line: text.slice(0, start.index).split('\n').length };

                break;
            }
        }
    }
}

// Each form of a view, from its opening tag to its end.
function* forms(text) {
    for (const start of text.matchAll(/<form\b/g)) {
        const end = text.indexOf('</form>', start.index);

        if (end > 0) {
            yield { body: text.slice(start.index, end), start: start.index, end, line: text.slice(0, start.index).split('\n').length };
        }
    }
}

const isSubmit = tag => !/\stype="(?:button|reset)"/.test(tag);
const formOf = tag => /\sform="([^"]+)"/.exec(tag)?.[1];
const approves = tag => /\s(?:name="approve"|value="Approve"|formaction="@Url\.Action\("Approve")/.test(tag);
const isOneLine = tag => !/\stype=/.test(tag) || oneLineTypes.test(tag);

describe('Enter in a field', () => {
    const all = views();

    // The submit buttons an editor's card (a shape in someone else's form) sends to an address of its own.
    const cardButtons = all
        .filter(({ name }) => name.endsWith('.Edit.cshtml'))
        .flatMap(({ name, text }) => {
            const own = [...forms(text)];

            return [...tags(text, 'button')]
                .filter(({ tag, index }) => isSubmit(tag) && /\s(?:formaction|asp-action)=/.test(tag) && !own.some(form => index > form.start && index < form.end))
                .map(({ tag, line }) => ({ name, tag, line }));
        });

    // The ids of the forms that hold no field of their own.
    const formIds = all.flatMap(({ name, text }) => [...tags(text, 'form')]
        .map(({ tag }) => /\sid="([^"@]+)"/.exec(tag)?.[1])
        .filter(Boolean)
        .map(id => ({ id, name })));

    it('is checked on real buttons, so the checks below are not passing on nothing', () => {
        expect(cardButtons.length).toBeGreaterThan(5);
        expect(all.flatMap(({ text }) => [...forms(text)]).filter(({ body }) => [...tags(body, 'button')].some(({ tag }) => approves(tag))).length).toBeGreaterThan(2);
    });

    it('never presses a card\'s own button instead of Save', () => {
        const offenders = cardButtons
            .filter(({ name, tag }) => !formOf(tag) && !reviewedExceptions.has(name))
            .map(({ name, line }) => `${name}:${line}`);

        expect(offenders, 'Give the button form="..." and an empty form of its own.').toEqual([]);
    });

    // A button whose form is not on the page does nothing at all, without a message.
    it('leaves each of those buttons a form that exists once', () => {
        const offenders = cardButtons
            .map(button => ({ ...button, form: formOf(button.tag) }))
            .filter(({ form }) => form)
            .map(button => ({ ...button, found: formIds.filter(({ id }) => id === button.form).length }))
            .filter(({ found }) => found !== 1)
            .map(({ name, line, form, found }) => `${name}:${line}: ${found} forms with the id "${form}"`);

        expect(offenders).toEqual([]);
    });

    // The decision needs its note, so the note stays in the form. In a textarea Enter starts a new line.
    it('never approves something from its note', () => {
        const offenders = all.flatMap(({ name, text }) => [...forms(text)]
            .filter(({ body }) => {
                const first = [...tags(body, 'button')].find(({ tag }) => isSubmit(tag) && !formOf(tag));

                return first && approves(first.tag) && [...tags(body, 'input')].some(({ tag }) => isOneLine(tag));
            })
            .map(({ line }) => `${name}:${line}`));

        expect(offenders, 'Make the note a textarea.').toEqual([]);
    });
});
