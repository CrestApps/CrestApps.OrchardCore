import { readdirSync, readFileSync } from 'node:fs';
import { basename, join } from 'node:path';
import { describe, expect, it } from 'vitest';

// The List layout of an admin list renders each record as its `{Model}_SummaryAdmin` shape, from the row template
// `Views/{Model}.SummaryAdmin.cshtml`. Without it the page fails in that layout while the Grid layout still works, and
// only opening the page shows it.
const sourceDirectory = 'src';

// Models whose rows render another record's shape, so the template has that record's name.
const reviewedExceptions = new Map([['OmnichannelActivityListEntry', 'OmnichannelActivityContainer']]);

const files = readdirSync(sourceDirectory, { recursive: true }).filter(path => !/[\\/](?:obj|bin|node_modules)[\\/]/.test(path));
const templates = new Set(files.filter(path => path.endsWith('.SummaryAdmin.cshtml')).map(path => basename(path).slice(0, -'.SummaryAdmin.cshtml'.length)));
const models = new Set();

for (const path of files.filter(path => /Modules[\\/].*\.(?:cs|cshtml)$/.test(path))) {
    for (const [, model] of readFileSync(join(sourceDirectory, path), 'utf8').matchAll(/AdminListContext<([\w.]+)>/g)) {
        models.add(model.split('.').at(-1));
    }
}

describe('admin list records', () => {
    it('have a row template for the List layout', () => {
        const offenders = [...models].filter(model => model !== 'TModel' && !templates.has(reviewedExceptions.get(model) ?? model));

        expect(offenders).toEqual([]);
    });

    it('are found, and only exceptions that still exist are listed', () => {
        expect(models).toContain('PayRun');
        expect([...reviewedExceptions.keys()].filter(model => !models.has(model))).toEqual([]);
    });
});
