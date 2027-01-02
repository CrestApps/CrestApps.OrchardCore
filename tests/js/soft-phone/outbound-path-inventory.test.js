import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';

// The calls the soft phone's own script places through a provider SDK. They are rows V2 and V3 of table 2.2 of
// docs/engineering/big-bets/07-call-simulation-and-calling-rules.md; OutboundPathInventoryTests keeps the same list for
// the compiled code. Every call asks the outbound rules on the server first, so a new place that starts one is reviewed
// before it is added here.
const reviewed = [
    { file: 'js/soft-phone.js', call: 'new Inviter', count: 1, rows: ['V2', 'V3'] },
    { file: 'js/soft-phone.js', call: 'newCall', count: 1, rows: ['V2', 'V3'] },
];

const assets = fileURLToPath(new URL('../../../src/Modules/CrestApps.OrchardCore.Telephony/Assets', import.meta.url));

const patterns = [
    { call: 'new Inviter', expression: /\bInviter\s*\(/g },
    { call: 'newCall', expression: /\.newCall\s*\(/g },
];

function scripts(folder) {
    return readdirSync(folder).flatMap(name => {
        const path = join(folder, name);

        return statSync(path).isDirectory() ? scripts(path) : /\.(js|mjs|ts)$/.test(name) ? [path] : [];
    });
}

function findCalls() {
    return scripts(assets).flatMap(path => {
        const source = readFileSync(path, 'utf8');

        return patterns
            .map(({ call, expression }) => ({
                file: relative(assets, path).replaceAll('\\', '/'),
                call,
                count: (source.match(expression) ?? []).length,
            }))
            .filter(found => found.count > 0);
    });
}

describe('the calls the soft phone script places itself', () => {
    it('are all reviewed', () => {
        expect(findCalls()).toEqual(reviewed.map(({ file, call, count }) => ({ file, call, count })));
    });
});
