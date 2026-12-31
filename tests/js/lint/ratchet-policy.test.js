import { describe, expect, it } from 'vitest';
import { dropsFail, whenAnOffenderShrinks } from './ratchet-policy.js';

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
});
