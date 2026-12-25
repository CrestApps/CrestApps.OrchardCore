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

// The messages sent while the AI is still answering wait on cards. Their texts are the defaultLabels of chat-queue.js,
// and the AI chat and the chat interactions both get them from ChatQueueTexts, with the line under a stopped answer.
const queueTexts = read('src/Core/CrestApps.OrchardCore.AI.Core/Services/ChatQueueTexts.cs');
const queueScript = read('src/Modules/CrestApps.OrchardCore.Resources/wwwroot/vendors/crestapps/chat-queue.js');
const interactionScript = read('src/Modules/CrestApps.OrchardCore.AI.Chat.Interactions/wwwroot/scripts/chat-interaction.js');
const interactionView = read('src/Modules/CrestApps.OrchardCore.AI.Chat.Interactions/Views/ChatInteractionChat.cshtml');

const defaultQueueLabels = toMap((queueScript.match(/defaultLabels = \{([\s\S]*?)\n\s*\};/)?.[1] ?? '').matchAll(/^\s*(\w+): "([^"]*)",?\r?$/gm));
const localizedQueueLabels = toMap(queueTexts.matchAll(/^\s*\["(\w+)"\] = S\["([^"]*)"\]\.Value,\r?$/gm));
const stoppedLabel = (script) => script.match(/^\s*stoppedLabel: "([^"]*)",?$/m)?.[1];
const placeholders = (text) => text.match(/\{\d+\}/g) ?? [];

describe('the texts of the AI chat', () => {
    it('finds the texts and the tools in the scripts', () => {
        expect(Object.keys(defaultTexts)).toContain('aguiAllowLabel');
        expect(Object.keys(defaultTexts)).toContain('earlierMessagesLabel');
        expect(pageToolNames).toContain('page_navigate');
    });

    it('passes every text of the chat script, with the same English and placeholders', () => {
        expect(localizedTexts).toEqual(defaultTexts);
    });

    it('passes every label of the message queue, with the same placeholders', () => {
        expect(Object.keys(defaultQueueLabels)).toContain('sendNow');
        expect(Object.keys(localizedQueueLabels).sort()).toEqual(Object.keys(defaultQueueLabels).sort());

        for (const [name, text] of Object.entries(defaultQueueLabels)) {
            expect(placeholders(localizedQueueLabels[name]), name).toEqual(placeholders(text));
        }
    });

    it('passes the line under a stopped answer to the AI chat and the chat interactions', () => {
        const localized = queueTexts.match(/chatConfig\["stoppedLabel"\] = S\["([^"]*)"\]\.Value/)?.[1];

        expect(localized).toBeTruthy();
        expect(stoppedLabel(chatScript)).toBe(localized);
        expect(stoppedLabel(interactionScript)).toBe(localized);
        expect(configuration).toContain('_queueTexts.AddTo(chatConfig);');
        expect(interactionView).toContain('ChatQueueTexts.AddTo(');
    });

    it('names every page tool', () => {
        expect(Object.keys(localizedToolNames).sort()).toEqual([...new Set(pageToolNames)].sort());
    });
});
