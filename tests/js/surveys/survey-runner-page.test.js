// @vitest-environment jsdom
import { beforeEach, describe, expect, it, vi } from 'vitest';

const showWhen = (source, operator, ...values) => ({ Conditions: [{ Source: source, Operator: operator, Values: values }] });

const question = (id, { hidden = false, withheld = false, control = `<input type="text" name="q.${id}">` } = {}) =>
    `<div data-question-id="${id}" data-survey-locked="" data-survey-withheld="${withheld ? 'true' : ''}"${hidden ? ' hidden' : ''}>${control}</div>`;

const shown = (id) => !document.querySelector(`[data-question-id="${id}"]`).hidden;

/**
 * Loads the runner on a page of a survey, as the browser does.
 */
async function open(rules, questions, { serverRules = '' } = {}) {
    document.body.innerHTML = `
        <form data-survey-form data-evaluate-url="/evaluate" data-server-rules="${serverRules}">
            <script type="application/json" data-survey-rules>${JSON.stringify(rules)}</script>
            ${questions.join('')}
        </form>`;

    vi.resetModules();
    await import('../../../src/Modules/CrestApps.OrchardCore.Surveys/Assets/js/survey-runner.js');
}

const type = (id, value) => {
    const input = document.querySelector(`[name="q.${id}"]`);

    input.value = value;
    input.dispatchEvent(new Event('input', { bubbles: true }));
};

describe('a question another one reads', () => {
    beforeEach(() => {
        vi.unstubAllGlobals();
    });

    it('reads as empty when it is hidden because nothing is carried forward to it', async () => {
        // The server asks why nothing was picked, so hiding the question would refuse the page for good.
        await open({ 'q:why': showWhen('liked', 'IsEmpty') }, [question('liked', { hidden: true, control: '' }), question('why')]);

        expect(shown('why')).toBe(true);
    });

    it('is withheld when a rule of the server hides it', async () => {
        await open({ 'q:why': showWhen('liked', 'IsEmpty') }, [question('liked', { hidden: true, withheld: true }), question('why', { hidden: true })]);

        expect(shown('why')).toBe(false);
    });

    it('is withheld, or no longer, as the server answers', async () => {
        const answer = (withheld) => ({ ok: true, status: 200, headers: new Headers(), json: async () => ({ ok: true, hiddenQuestionIds: withheld ? ['liked', 'why'] : ['liked'], withheldQuestionIds: withheld ? ['liked'] : [], hiddenChoiceIds: {}, texts: {}, errors: {} }) });
        const fetch = vi.fn(async () => answer(true));

        vi.stubGlobal('fetch', fetch);
        await open({ 'q:why': showWhen('liked', 'IsEmpty') }, [question('again'), question('liked', { hidden: true, control: '' }), question('why')], { serverRules: 'q:liked' });

        type('again', 'no');
        await vi.waitFor(() => expect(shown('why')).toBe(false));

        // The next answer changes nothing until the server says so.
        fetch.mockImplementation(async () => answer(false));
        type('again', 'yes');
        expect(shown('why')).toBe(false);
        await vi.waitFor(() => expect(shown('why')).toBe(true));
        type('why', 'x');
        expect(shown('why')).toBe(true);
    });
});
