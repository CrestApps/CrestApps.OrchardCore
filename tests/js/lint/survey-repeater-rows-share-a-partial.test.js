import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// A list editor of the Surveys designer (choices, endings, branches, pools) renders its saved rows and the template of
// a new row from one partial, so a new row never misses a field a saved row has (an image, a redirect, a formula, a box).
const views = join(__dirname, '..', '..', '..', 'src', 'Modules', 'CrestApps.OrchardCore.Surveys', 'Views');

const editors = [
    ['SurveyChoices.Edit.cshtml', ['_SurveyChoiceRow']],
    ['SurveyDefinitionEndings.Edit.cshtml', ['_SurveyEndingRow']],
    [join('SurveyDesigner', '_SurveyPageEditor.cshtml'), ['_SurveyBranchRow', '_SurveyPoolRow']],
];

describe('Surveys list editors', () => {
    it.each(editors)('%s renders its rows and their template from the same partial', (file, partials) => {
        const text = readFileSync(join(views, file), 'utf8');
        const templates = [...text.matchAll(/<template data-repeater-template>([\s\S]*?)<\/template>/g)].map(match => match[1]);

        expect(templates).toHaveLength(partials.length);

        partials.forEach((partial, index) => {
            const uses = text.split(`<partial name="${partial}"`).length - 1;

            const template = templates[index].trim();

            expect(template.startsWith(`<partial name="${partial}"`) && template.endsWith('/>')).toBe(true);
            expect(uses).toBe(2);
        });
    });
});
