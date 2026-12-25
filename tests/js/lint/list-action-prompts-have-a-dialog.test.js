import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// A row action button with data-list-prompt="Action" asks for its reason or reference in the list's prompt dialog, a
// modal whose data-list-action-prompt attribute names that action. Without the dialog in the module's views the
// button submits at once, without the words the action needs, so each one must have its dialog.
const modules = join('src', 'Modules');
const skipped = new Set(['bin', 'obj', 'node_modules', 'wwwroot', 'Assets']);

function views(directory) {
    return readdirSync(directory, { withFileTypes: true }).flatMap(entry => {
        if (entry.isDirectory()) {
            return skipped.has(entry.name) ? [] : views(join(directory, entry.name));
        }

        return entry.name.endsWith('.cshtml') ? [{ path: join(directory, entry.name), text: readFileSync(join(directory, entry.name), 'utf8') }] : [];
    });
}

const byModule = new Map(readdirSync(modules, { withFileTypes: true })
    .filter(entry => entry.isDirectory())
    .map(entry => [entry.name, views(join(modules, entry.name))]));

describe('list action prompts', () => {
    it('every data-list-prompt action has a dialog in its module', () => {
        const missing = [];

        for (const [module, moduleViews] of byModule) {
            const served = new Set(moduleViews.flatMap(view => [...view.text.matchAll(/data-list-action-prompt="([^"]*)"/g)]
                .flatMap(match => match[1].split(/\s+/).filter(Boolean))));

            for (const view of moduleViews) {
                for (const match of view.text.matchAll(/data-list-prompt="([^"]+)"/g)) {
                    if (!served.has(match[1])) {
                        missing.push(`${view.path}: ${match[1]} (${module})`);
                    }
                }
            }
        }

        expect(missing).toEqual([]);
    });

    it('finds the prompts it guards', () => {
        // The guard reads the views where the prompts live; if they move, it must still find them.
        const invoicing = byModule.get('CrestApps.OrchardCore.Invoicing') ?? [];

        expect(invoicing.some(view => /data-list-prompt="/.test(view.text))).toBe(true);
        expect(invoicing.some(view => /data-list-action-prompt="/.test(view.text))).toBe(true);
    });
});
