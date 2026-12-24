import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// The actions of an admin list row keep their width beside its text. Buttons are narrow enough for that; a text field is
// not, and on a phone it left the title and the description one letter per line. A row whose actions hold a field puts
// them below the text on small screens: copy the row template from PaymentIssue.SummaryAdmin.cshtml.
const modulesDirectory = join('src', 'Modules');

// Fields that sit below the row's text already, because their driver places them in another zone than the actions.
const reviewedExceptions = new Set([
    'CrestApps.OrchardCore.ContactCenter/SharedVoicemailEntry.Resolve',
    'CrestApps.OrchardCore.Learning.Classes/ClassRosterRow.Attendance',
]);

// Rows named after their view model rather than the record.
const rowNames = new Map([['PredictabilityPayEntry', 'PredictabilityPayRowViewModel']]);

const field = /<(?:select|textarea)\b|<input\b(?![^>]*type="(?:hidden|checkbox)")/;
const stacks = /<div class="col-12 col-md">[\s\S]*<div class="col-12 col-md-auto /;

const actionsWithFields = [];

for (const module of readdirSync(modulesDirectory)) {
    const views = join(modulesDirectory, module, 'Views');
    let items = [];

    try {
        items = readdirSync(join(views, 'Items'));
    } catch {
        // The module has no such views.
    }

    for (const item of items.filter(name => name.endsWith('.SummaryAdmin.cshtml'))) {
        if (field.test(readFileSync(join(views, 'Items', item), 'utf8'))) {
            const name = item.slice(0, -'.SummaryAdmin.cshtml'.length);
            const record = name.split('.')[0];

            actionsWithFields.push({ key: `${module}/${name}`, row: join(views, `${rowNames.get(record) ?? record}.SummaryAdmin.cshtml`) });
        }
    }
}

describe('admin list rows with a field in their actions', () => {
    it('put the actions below the text on small screens', () => {
        const offenders = actionsWithFields
            .filter(({ key, row }) => !reviewedExceptions.has(key) && !stacks.test(readFileSync(row, 'utf8')))
            .map(({ key }) => key);

        expect(offenders).toEqual([]);
    });

    it('finds the rows it is about, and lists only exceptions that still exist', () => {
        const keys = actionsWithFields.map(({ key }) => key);

        expect(keys).toContain('CrestApps.OrchardCore.Transactions/PaymentIssue.Resolve');
        expect([...reviewedExceptions].filter(key => !keys.includes(key))).toEqual([]);
    });
});
