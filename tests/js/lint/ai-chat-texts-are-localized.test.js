import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// The chat script and the page tools come from CrestApps.Core's npm packages. Every text the chat shows and every page
// tool it names has an English default there, so a text an update adds still works, but stays in English in every
// culture. AIChatUIConfiguration passes the localized texts; this test fails when an update adds one it does not pass.
const root = join(__dirname, '..', '..', '..');
const read = (path) => readFileSync(join(root, path), 'utf8');

const configuration = read('src/Modules/CrestApps.OrchardCore.AI.Chat/Services/AIChatUIConfiguration.cs');
const chatScript = read('src/Modules/CrestApps.OrchardCore.AI.Chat/wwwroot/scripts/ai-chat.js');
const pageTools = read('src/Modules/CrestApps.OrchardCore.AI.WebMcp/wwwroot/scripts/webmcp-page-tools.js');

const toMap = (matches) => Object.fromEntries([...matches].map((match) => [match[1], match[2]]));

const defaultTexts = toMap(chatScript.matchAll(/^\s*((?:agui\w+|\w*[mM]essages\w*)(?:Label|Prompt)): "([^"]*)",?$/gm));
const localizedTexts = toMap(configuration.matchAll(/Set\(chatConfig, "(\w+)", S\["([^"]*)"\]\);/g));
const localizedToolNames = toMap(configuration.matchAll(/\["(page_\w+)"\] = S\["([^"]*)"\]\.Value/g));
const pageToolNames = [...pageTools.matchAll(/^\s*name: "(page_\w+)",?$/gm)].map((match) => match[1]);

describe('the texts of the AI chat', () => {
    it('finds the texts and the tools in the scripts', () => {
        expect(Object.keys(defaultTexts)).toContain('aguiAllowLabel');
        expect(Object.keys(defaultTexts)).toContain('earlierMessagesLabel');
        expect(pageToolNames).toContain('page_navigate');
    });

    it('passes every text of the chat script, with the same English and placeholders', () => {
        expect(localizedTexts).toEqual(defaultTexts);
    });

    it('names every page tool', () => {
        expect(Object.keys(localizedToolNames).sort()).toEqual([...new Set(pageToolNames)].sort());
    });
});
