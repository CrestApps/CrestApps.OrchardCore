import { readdirSync, readFileSync } from 'node:fs';
import { join, sep } from 'node:path';
import { describe, expect, it } from 'vitest';

// Bootstrap's display classes are `!important`, and so win over the `hidden` attribute: `<div class="d-flex" hidden>` is
// shown. Put the class on an element inside the hidden one. `d-none` hides too, and wins over the ones without a breakpoint.
const sourceDirectory = 'src';
const displayClass = /(?<![\w-])d-(?:(?:sm|md|lg|xl|xxl)-)?(?:inline|inline-block|block|grid|inline-grid|table|table-row|table-cell|flex|inline-flex)(?![\w-])/;
const hidesByClass = /^(?=.*(?<![\w-])d-none(?![\w-]))(?!.*(?<![\w-])d-(?:sm|md|lg|xl|xxl)-)/s;

// A tag whose attributes can hold Razor with quotes and `>` of its own.
const openTag = /<[a-z][\w-]*(?=\s)(?:"[^"]*"|'[^']*'|[^"'>])*>/gi;
const hiddenAttribute = /\shidden(?=[\s=>/])/;

function* views(directory) {
    for (const entry of readdirSync(directory, { withFileTypes: true })) {
        const path = join(directory, entry.name);

        if (entry.isDirectory()) {
            if (!['bin', 'obj', 'node_modules', 'wwwroot'].includes(entry.name)) {
                yield* views(path);
            }
        } else if (entry.name.endsWith('.cshtml') || entry.name.endsWith('.liquid')) {
            yield path;
        }
    }
}

export function findShownThoughHidden(text) {
    return [...text.matchAll(openTag)]
        .map(match => match[0])
        .filter(tag => {
            const classes = /\sclass\s*=\s*(?:"([^"]*)"|'([^']*)')/i.exec(tag);
            const attributes = tag.replace(/=\s*(?:"[^"]*"|'[^']*')/g, '=');
            const names = classes?.[1] ?? classes?.[2] ?? '';

            return hiddenAttribute.test(attributes) && displayClass.test(names) && !hidesByClass.test(names);
        });
}

describe('hidden elements', () => {
    it('are not shown by a display class', () => {
        const offenders = [];

        for (const path of views(sourceDirectory)) {
            for (const tag of findShownThoughHidden(readFileSync(path, 'utf8'))) {
                offenders.push(`${path.split(sep).join('/')}: ${tag.replace(/\s+/g, ' ')}`);
            }
        }

        expect(offenders).toEqual([]);
    });

    it('are recognized however they are written', () => {
        expect(findShownThoughHidden('<div class="d-flex gap-2" data-tools hidden>')).toHaveLength(1);
        expect(findShownThoughHidden('<div hidden="@(Model.Count > 0)" class="mb-2 d-md-block">')).toHaveLength(1);
        expect(findShownThoughHidden('<div class="d-none d-md-flex" hidden>')).toHaveLength(1);
        expect(findShownThoughHidden('<div class="mb-2" hidden><div class="d-flex">')).toHaveLength(0);
        expect(findShownThoughHidden('<div class="d-none d-flex" hidden>')).toHaveLength(0);
        expect(findShownThoughHidden('<span class="visually-hidden d-block">')).toHaveLength(0);
        expect(findShownThoughHidden('<i class="d-inline" aria-hidden="true">')).toHaveLength(0);
    });
});
