import { readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';
import { describe, expect, it } from 'vitest';

// A repeater table's actions column has a `visually-hidden` header, which Bootstrap positions absolutely. When the
// table is wider than its `table-responsive` frame, that header is placed against the nearest positioned ancestor
// outside the frame and makes the whole admin page scroll sideways. A `position-relative` frame keeps it inside.
const modules = join(__dirname, '..', '..', '..', 'src', 'Modules');

function views(dir, found = []) {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
        const path = join(dir, entry.name);

        if (entry.isDirectory()) {
            if (!['bin', 'obj', 'node_modules', 'wwwroot'].includes(entry.name)) {
                views(path, found);
            }
        } else if (entry.name.endsWith('.cshtml')) {
            found.push(path);
        }
    }

    return found;
}

describe('Repeater tables', () => {
    it('keep their positioned headers inside the table frame', { timeout: 30000 }, () => {
        const offenders = [];

        for (const view of views(modules)) {
            for (const match of readFileSync(view, 'utf8').matchAll(/<div\b[^>]*\bdata-repeater-table\b[^>]*>/g)) {
                const tag = match[0];

                if (/class="[^"]*\btable-responsive\b/.test(tag) && !/class="[^"]*\bposition-relative\b/.test(tag)) {
                    offenders.push(relative(modules, view).replaceAll('\\', '/'));
                }
            }
        }

        expect(offenders).toEqual([]);
    });
});
