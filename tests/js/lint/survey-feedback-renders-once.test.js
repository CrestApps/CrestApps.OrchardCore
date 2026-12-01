import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';
import { describe, expect, it } from 'vitest';

// An answer's feedback (right or wrong, the right answer, the feedback texts) is shown by the SurveyQuestion_Respond
// wrapper only, for every question type and every template override. A SurveyControl template that renders it again
// shows it twice on the review.
const root = join(__dirname, '..', '..', '..', 'src', 'Modules');
const wrapper = join(root, 'CrestApps.OrchardCore.Surveys', 'Views', 'SurveyQuestion.Respond.cshtml');

function views(dir, found = []) {
    for (const name of readdirSync(dir)) {
        if (name === 'node_modules' || name === 'bin' || name === 'obj' || name === 'wwwroot') {
            continue;
        }

        const path = join(dir, name);

        if (statSync(path).isDirectory()) {
            views(path, found);
        } else if (name.endsWith('.cshtml')) {
            found.push(path);
        }
    }

    return found;
}

describe('Survey answer feedback', () => {
    it('is rendered by the question wrapper once', () => {
        const text = readFileSync(wrapper, 'utf8');

        expect(text.match(/class="survey-feedback/g) ?? []).toHaveLength(1);
    });

    it('is not rendered again by a question type template', () => {
        const offenders = [];

        for (const module of readdirSync(root).filter((name) => name.startsWith('CrestApps.OrchardCore.'))) {
            for (const file of views(join(root, module))) {
                const name = file.split(/[\\/]/).pop();

                if (name.startsWith('SurveyControl') && /survey-feedback/.test(readFileSync(file, 'utf8'))) {
                    offenders.push(relative(root, file));
                }
            }
        }

        expect(offenders).toEqual([]);
    });
});
