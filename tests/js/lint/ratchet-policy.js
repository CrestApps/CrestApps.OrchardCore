import { readFileSync } from 'node:fs';
import { join } from 'node:path';

const settingsPath = join(__dirname, '..', '..', 'ratchets.json');
const policies = ['Fail', 'Warn', 'FailOnMain'];

/**
 * Reads the switch every ratchet shares, C# and JavaScript: what happens when an offender shrinks. RatchetDropPolicy.cs
 * says what each value does.
 *
 * @returns {string} `Fail`, `Warn` or `FailOnMain`.
 */
export function whenAnOffenderShrinks() {
    const policy = JSON.parse(readFileSync(settingsPath, 'utf8')).whenAnOffenderShrinks;

    if (!policies.includes(policy)) {
        throw new Error(`"whenAnOffenderShrinks" in tests/ratchets.json is "${policy}", not one of ${policies.join(', ')}.`);
    }

    return policy;
}

/**
 * Returns whether an offender that shrank fails its ratchet.
 *
 * @param {string} policy What the switch says.
 * @param {string | undefined} gitRef The branch the build runs for (GITHUB_REF). Only a push to main is main: pull
 * requests and the merge queue build refs of their own.
 * @returns {boolean} Whether it fails.
 */
export function dropsFail(policy, gitRef) {
    return policy === 'Fail' || (policy === 'FailOnMain' && gitRef === 'refs/heads/main');
}
