import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { dropsFail, lowerCounts, whenAnOffenderShrinks } from './ratchet-policy.js';

// A line that records a number for a view: ['view', { fields: 3, ... }], or ['view', 3], or 'view': 3,
const recordedNumber = /^\s*(?:\[\s*'[^']+',|'[^']+':)\s*(?:\{\s*\w+:\s*)?\d+\s*[,}\]]/m;

// The same cases as RatchetTests.cs, so the C# and the JavaScript ratchets read the one switch the same way.
describe('an offender that shrank', () => {
    const main = 'refs/heads/main';
    const queue = 'refs/heads/gh-readonly-queue/main/pr-1802-0123456789abcdef';
    const pullRequest = 'refs/pull/1802/merge';

    it.each([
        ['Fail', main, true],
        ['Fail', queue, true],
        ['Fail', pullRequest, true],
        ['Fail', undefined, true],
        ['Warn', main, false],
        ['Warn', queue, false],
        ['Warn', pullRequest, false],
        ['Warn', undefined, false],
        ['FailOnMain', main, true],
        ['FailOnMain', queue, false],
        ['FailOnMain', pullRequest, false],
        ['FailOnMain', undefined, false],
    ])('under %s on %s fails: %s', (policy, gitRef, fails) => {
        expect(dropsFail(policy, gitRef)).toBe(fails);
    });

    it('is handled as the switch in tests/ratchets.json says', () => {
        expect(['Fail', 'Warn', 'FailOnMain']).toContain(whenAnOffenderShrinks());
    });

    it('gets its lower count, or loses its line, in the test that lists it', () => {
        const source = [
            'const reviewedExceptions = new Map([',
            "    ['Shop/Views/A.cshtml', { fields: 3, reason: 'fields: 3 of them' }],",
            "    ['Shop/Views/B.cshtml', { fields: 1, reason: 'one' }],",
            "    ['Shop/Views/C.cshtml', { fields: 2, reason: 'two' }],",
            ']);',
            'const reviewedPickers = new Map([',
            "    ['Shop/Views/A.cshtml', { pickers: 3, reason: 'three' }],",
            ']);',
        ];

        const lowered = lowerCounts(source.join('\n'), 'fields', [
            { key: 'Shop/Views/A.cshtml', recorded: 3, actual: 2 },
            { key: 'Shop/Views/B.cshtml', recorded: 1, actual: 0 },
        ]).split('\n');

        expect(lowered).toEqual([source[0], source[1].replace('{ fields: 3', '{ fields: 2'), ...source.slice(3)]);
    });
});

describe('a lint test that records a number for each view', () => {
    it.each([
        ["    ['Shop/Views/A.cshtml', { fields: 3, reason: 'three' }],", true],
        ["    ['Shop/Views/A.cshtml', 3],", true],
        ["    'Shop/Views/A.cshtml': 3,", true],
        ["    ['Shop/Views/A.cshtml', 'one card per repeated row'],", false],
    ])('is found by its line %s: %s', (line, found) => {
        expect(recordedNumber.test(line)).toBe(found);
    });

    it('reports what shrank through the switch', () => {
        const tests = readdirSync(__dirname)
            .filter(file => file.endsWith('.test.js') && file !== 'ratchet-policy.test.js')
            .map(file => ({ file, text: readFileSync(join(__dirname, file), 'utf8') }))
            .filter(({ text }) => recordedNumber.test(text));

        expect(tests.length).toBeGreaterThanOrEqual(2);
        expect(tests.filter(({ text }) => !text.includes('exceptionsNotNeeded(') && !text.includes('dropsThatFail(')).map(({ file }) => file)).toEqual([]);
    });
});
