import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';

// The soft phone's script places no call through a provider SDK: the server places every one, because it asks the
// outbound rules first (rows V2 and V3 of table 2.2 of docs/engineering/big-bets/07-call-simulation-and-calling-rules.md).
// OutboundPathInventoryTests keeps the list of the places that do for the compiled code.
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
    it('are none', () => {
        expect(findCalls()).toEqual([]);
    });
});
