import { readdirSync, readFileSync } from 'node:fs';
import { join, sep } from 'node:path';
import { describe, expect, it } from 'vitest';

// confirmAction hands only what has a value to the admin theme's dialog, and the theme fills in the rest from its own
// defaults, which are those of a deletion. A question with an empty title was titled "Delete" and answered with "OK":
// restoring a revision of an AI profile looked like deleting it.
const modulesDirectory = join('src', 'Modules');

const calls = readdirSync(modulesDirectory, { recursive: true })
    .map(file => String(file))
    .filter(file => file.endsWith('.js') && file.split(sep).includes('Assets') && !file.split(sep).some(part => part === 'node_modules' || part === 'bin' || part === 'obj'))
    .flatMap(file => [...readFileSync(join(modulesDirectory, file), 'utf8').matchAll(/(?<!function )\bconfirmAction\(\s*([^\s,)]+)/g)]
        .map(([, title]) => ({ file: file.split(sep).join('/'), title })));

describe('a question asked by a script', () => {
    it('is found, so the check below is not passing on nothing', () => {
        expect(calls.length).toBeGreaterThan(0);
    });

    it('has a title of its own', () => {
        expect(calls.filter(({ title }) => /^(?:''|""|``|null|undefined)$/.test(title)).map(({ file }) => file)).toEqual([]);
    });
});
