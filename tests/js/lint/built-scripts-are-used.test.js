import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { basename, join, sep } from 'node:path';
import { describe, expect, it } from 'vitest';

// A script a module builds reaches a page only when a resource definition or a view names its file. One that nothing
// names is still built, committed and shipped in the module's package: delete it with its Assets.json group.
const sourceDirectory = 'src';
const modulesDirectory = join(sourceDirectory, 'Modules');
const skippedDirectories = ['bin', 'obj', 'node_modules', 'wwwroot', 'Assets'];

function readSources() {
    return readdirSync(sourceDirectory, { recursive: true })
        .map(file => String(file))
        .filter(file => /\.(?:cs|cshtml|liquid)$/.test(file) && !file.split(sep).some(part => skippedDirectories.includes(part)))
        .map(file => readFileSync(join(sourceDirectory, file), 'utf8'));
}

function builtScripts() {
    return readdirSync(modulesDirectory)
        .map(module => ({ module, assets: join(modulesDirectory, module, 'Assets.json') }))
        .filter(({ assets }) => existsSync(assets))
        .flatMap(({ module, assets }) => JSON.parse(readFileSync(assets, 'utf8'))
            .filter(group => group.action === 'vite' && String(group.dest).endsWith('.js'))
            .map(group => ({ module, name: basename(group.dest, '.js') })));
}

// Read once while the file is collected, as in views-consistency.test.js.
const sources = readSources();
const scripts = builtScripts();

describe('built scripts', () => {
    it('are found', () => {
        expect(scripts.length).toBeGreaterThan(50);
    });

    it('are named by a resource definition or a view', () => {
        const unused = scripts
            .filter(({ name }) => !sources.some(text => text.includes(`/${name}.js`) || text.includes(`/${name}.min.js`)))
            .map(({ module, name }) => `${module}: ${name}.js`);

        expect(unused).toEqual([]);
    });
});
