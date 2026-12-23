import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// Reading innerHTML after setting textContent escapes < and &, and leaves quotes as they are. The scripts write the
// result into attributes too (title, aria-label, value), where a colleague's name with a quote ended the attribute and
// added one that ran as script in the soft phone.
function sources(directory) {
    return readdirSync(directory, { withFileTypes: true }).flatMap(entry => {
        if (entry.isDirectory()) {
            return ['bin', 'obj', 'node_modules', 'wwwroot'].includes(entry.name) ? [] : sources(join(directory, entry.name));
        }

        return /\.(?:cshtml|js|ts)$/.test(entry.name) ? [join(directory, entry.name)] : [];
    });
}

describe('values written into HTML', () => {
    const all = [...sources('src/Modules'), ...sources('src/Themes')].map(path => ({ path, text: readFileSync(path, 'utf8') }));
    const helpers = all.flatMap(({ path, text }) => [...text.matchAll(/(?:textContent = [^;]+|createTextNode\([^;]+);\s+return (\w+\.innerHTML[^;]*(?:;'[^;]*)*;)/g)]
        .map(match => ({ path, result: match[1] })));

    it('go through helpers that are found, so the check below is not passing on nothing', () => {
        expect(helpers.length).toBeGreaterThan(5);
    });

    it('have their quotes escaped by every helper', () => {
        expect(helpers.filter(({ result }) => !result.includes('&quot;') || !result.includes('&#39;')).map(({ path }) => path)).toEqual([]);
    });

    it('are never a name or a text as it is', () => {
        const value = /\.(?:name|title|description|label|displayName|fileName)\b/i;
        const raw = all.flatMap(({ path, text }) => text.split(/\r?\n/)
            .map((line, index) => ({ line, number: index + 1 }))
            .filter(({ line }) => /\.innerHTML\s*\+?=[^=]|^\s*html\s*\+=/.test(line))
            .filter(({ line }) => value.test(line.slice(line.indexOf('=')).replace(/\b\w*[eE]sc(?:ape)?(?:Html)?\([^()]*(?:\([^()]*\)[^()]*)*\)/g, '')))
            .map(({ line, number }) => `${path}:${number}: ${line.trim()}`));

        expect(raw).toEqual([]);
    });

    // Leaflet writes a string label with innerHTML. An element, or the helper of crestapps-map.js that makes one, is safe.
    it('do not reach the label of a map as a string', () => {
        const labels = all.flatMap(({ path, text }) => [...text.matchAll(/\.(?:bindTooltip|bindPopup|setTooltipContent|setPopupContent)\((.{0,60})/g)]
            .filter(([, argument]) => !/^(?:content|element)\(/.test(argument))
            .map(([call]) => `${path}: ${call}`));

        expect(labels).toEqual([]);
    });
});
