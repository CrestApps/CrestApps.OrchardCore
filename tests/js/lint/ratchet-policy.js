import { readFileSync, writeFileSync } from 'node:fs';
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

/**
 * Handles the offenders that shrank as the switch says: returns them when they fail their ratchet, and only warns when they
 * don't.
 *
 * @param {string[]} drops A line for each offender that shrank.
 * @returns {string[]} The lines that fail the test.
 */
export function dropsThatFail(drops) {
    if (drops.length === 0 || dropsFail(whenAnOffenderShrinks(), process.env.GITHUB_REF)) {
        return drops;
    }

    console.warn(`Run ./tests/lower-ratchets.ps1 to keep these gains:\n${drops.join('\n')}`);

    return [];
}

/**
 * Compares reviewed exceptions, which a lint test keeps with a count each, with what the views still hold.
 *
 * @param {Map<string, object>} exceptions The exceptions, by view.
 * @param {string} unit The property that holds the count, such as `fields`.
 * @param {(key: string) => number} count Counts what a view holds today; 0 for a view that is gone.
 * @param {string} testFile The test the exceptions are written in, which ./tests/lower-ratchets.ps1 lowers.
 * @returns {string[]} The lines that fail the test.
 */
export function exceptionsNotNeeded(exceptions, unit, count, testFile) {
    const drops = [...exceptions]
        .map(([key, exception]) => ({ key, recorded: exception[unit], actual: count(key) }))
        .filter(({ recorded, actual }) => actual < recorded);

    if (drops.length > 0 && ['1', 'true'].includes(process.env.LOWER_RATCHETS)) {
        writeFileSync(testFile, lowerCounts(readFileSync(testFile, 'utf8'), unit, drops));

        return [];
    }

    return dropsThatFail(drops.map(({ key, recorded, actual }) => `${key}: ${actual} ${unit}, recorded ${recorded}`));
}

/**
 * Lowers the counts of exceptions in the source of a test, where each is one line: ['view', { fields: 3, reason: '...' }],
 *
 * @param {string} source The source.
 * @param {string} unit The property that holds the count.
 * @param {{ key: string, recorded: number, actual: number }[]} drops The exceptions with a count that is too high.
 * @returns {string} The source with the lower counts, and without the exceptions no longer needed.
 */
export function lowerCounts(source, unit, drops) {
    return source.split('\n').flatMap(line => {
        const drop = drops.find(({ key, recorded }) => line.trimStart().startsWith(`['${key}', { ${unit}: ${recorded},`));

        if (!drop) {
            return [line];
        }

        return drop.actual === 0 ? [] : [line.replace(`{ ${unit}: ${drop.recorded},`, `{ ${unit}: ${drop.actual},`)];
    }).join('\n');
}
