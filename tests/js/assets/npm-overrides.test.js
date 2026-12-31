import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';

// The "overrides" of a package.json replace vulnerable transitive packages. In a repository with workspaces, npm 11 drops
// them without a warning for the dependencies of a package it bumps: a Dependabot bump of @telnyx/webrtc once brought
// uuid 7 and 8 back that way, and the security alert with them. npm 12 keeps them, so when this test fails, resolve the
// package it names again with `npx npm@12 update <package> --package-lock-only` and commit the lockfile.
const folders = ['', 'src/CrestApps.Docs/'];

function readJson(path) {
    return JSON.parse(readFileSync(fileURLToPath(new URL(`../../../${path}`, import.meta.url)), 'utf8'));
}

function parseVersion(version) {
    const match = /^(\d+)\.(\d+)\.(\d+)$/.exec(version);

    if (!match) {
        throw new Error(`Unsupported version '${version}'.`);
    }

    return match.slice(1).map(Number);
}

// Besides a dependency of the root package ("$name"), the overrides only use caret ranges of a released version (^1.2.3 or
// ^0.2.3).
function satisfies(version, range) {
    if (!range.startsWith('^')) {
        throw new Error(`Unsupported override range '${range}'. Use a caret range, or teach this test the new form.`);
    }

    const actual = parseVersion(version);
    const minimum = parseVersion(range.slice(1));
    const fixedParts = minimum[0] > 0 ? 1 : 2;

    for (let i = 0; i < 3; i++) {
        if (actual[i] !== minimum[i]) {
            return i >= fixedParts && actual[i] > minimum[i];
        }
    }

    return true;
}

function findCopies(packages, name) {
    return Object.keys(packages).filter((path) => path === `node_modules/${name}` || path.endsWith(`/node_modules/${name}`));
}

// Finds the copy of a package that Node loads for the package at the given path.
function resolveFrom(packages, path, name) {
    for (let folder = path; ; folder = folder.slice(0, Math.max(folder.lastIndexOf('/node_modules/'), 0))) {
        const candidate = `${folder ? `${folder}/` : ''}node_modules/${name}`;

        if (packages[candidate]) {
            return candidate;
        }

        if (!folder) {
            return null;
        }
    }
}

// An override written as "$name" asks for what the root package itself depends on.
function resolveRange(packages, range) {
    if (!range.startsWith('$')) {
        return range;
    }

    const { dependencies, devDependencies } = packages[''] ?? {};
    const resolved = { ...devDependencies, ...dependencies }[range.slice(1)];

    if (!resolved) {
        throw new Error(`The override '${range}' names no dependency of the root package.`);
    }

    return resolved;
}

function findIgnoredOverrides(overrides, packages) {
    const ignored = [];

    const check = (path, name, override, parent) => {
        const copy = path ? packages[path] : null;
        const range = resolveRange(packages, override);

        // A local package ("file:folder") has no version in the lockfile: each copy has to be a link to its folder.
        const isHonored = range.startsWith('file:')
            ? copy?.link === true && copy.resolved === range.slice('file:'.length)
            : copy?.version && satisfies(copy.version, range);

        if (!isHonored) {
            ignored.push(`${name} ${override}${parent ? ` for ${parent}` : ''}: ${copy?.version ?? copy?.resolved ?? 'missing'}`);
        }
    };

    for (const [name, value] of Object.entries(overrides)) {
        for (const path of findCopies(packages, name)) {
            if (typeof value === 'string') {
                check(path, name, value);
                continue;
            }

            for (const [child, range] of Object.entries(value)) {
                check(resolveFrom(packages, path, child), child, range, path);
            }
        }
    }

    return ignored;
}

describe('npm overrides', () => {
    it.each(folders)("are honored by '%spackage-lock.json'", (folder) => {
        const { overrides } = readJson(`${folder}package.json`);
        const { packages } = readJson(`${folder}package-lock.json`);

        expect(findIgnoredOverrides(overrides, packages)).toEqual([]);
    });

    it('are reported when a lockfile holds an older, newer major or missing copy', () => {
        const overrides = { flat: '^2.1.0', parent: { child: '^11.1.1' }, zero: '^0.8.3' };
        const packages = {
            'node_modules/flat': { version: '2.1.0' },
            'node_modules/a/node_modules/flat': { version: '2.0.9' },
            'node_modules/b/node_modules/flat': { version: '3.0.0' },
            'node_modules/child': { version: '7.0.3' },
            'node_modules/parent': { version: '1.0.0' },
            'node_modules/parent/node_modules/child': { version: '11.2.0' },
            'node_modules/c/node_modules/parent': { version: '1.0.0' },
            'node_modules/zero': { version: '0.9.0' },
        };

        expect(findIgnoredOverrides(overrides, packages)).toEqual([
            'flat ^2.1.0: 2.0.9',
            'flat ^2.1.0: 3.0.0',
            'child ^11.1.1 for node_modules/c/node_modules/parent: 7.0.3',
            'zero ^0.8.3: 0.9.0',
        ]);
        expect(findIgnoredOverrides({ parent: { child: '^1.0.0' } }, { 'node_modules/parent': { version: '1.0.0' } }))
            .toEqual(['child ^1.0.0 for node_modules/parent: missing']);
    });

    it('are reported when a copy is not the local package that the root package names', () => {
        const overrides = { local: '$local', parent: { local: '$local' } };
        const packages = {
            '': { dependencies: { local: 'file:shims/local' } },
            'node_modules/local': { resolved: 'shims/local', link: true },
            'node_modules/a/node_modules/local': { version: '1.2.3' },
            'node_modules/b/node_modules/local': { resolved: 'shims/other', link: true },
            'node_modules/parent': { version: '1.0.0' },
        };

        expect(findIgnoredOverrides(overrides, packages)).toEqual(['local $local: 1.2.3', 'local $local: shims/other']);
        expect(findIgnoredOverrides({ local: '$local' }, { '': { devDependencies: { local: '^1.0.0' } }, 'node_modules/local': { version: '0.9.0' } }))
            .toEqual(['local $local: 0.9.0']);
        expect(() => findIgnoredOverrides({ local: '$other' }, packages)).toThrow("The override '$other' names no dependency of the root package.");
    });
});
