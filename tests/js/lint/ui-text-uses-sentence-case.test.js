import { readdirSync, readFileSync } from 'node:fs';
import { join, sep } from 'node:path';
import { describe, expect, it } from 'vitest';

// Every UI text is written in sentence case, as in Orchard Core (see "UI Text Casing" in AGENTS.md: "Edit content type",
// "Add role", "Save and continue", "Content definition"). The only exception is the name of a workflow activity or
// event, which is a name given to a thing and stays in Title Case. This check looks at the places that are easiest to
// get wrong: page titles, breadcrumb items, buttons, confirmation dialogs, list columns, and card, tab and column
// names. A word after the first one starts with a capital letter only when it is an acronym or has inner capitals
// (AI, MCP, GitHub), a product or proper name (`properNames`), the word after a colon or a dash, or part of a name
// quoted with single quotes that is written as it is on screen.
const sourceDirectory = 'src';
const properNames = new Set([
    'Orchard', 'Core', 'CrestApps', 'GitHub', 'Google', 'Microsoft', 'Azure', 'Telnyx', 'Twilio', 'Stripe', 'Plaid', 'Mailchimp', 'Moodle',
    'Elasticsearch', 'Lucene', 'Liquid', 'Razor', 'Markdown', 'JavaScript', 'OpenAI', 'Claude', 'Copilot', 'Ollama', 'Amazon', 'Excel',
    'Outlook', 'Anthropic', 'Gmail', 'Facebook', 'Twitter', 'LinkedIn', 'Asterisk', 'Canada', 'Canadian', 'English', 'United', 'States',
    'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday', 'January', 'February', 'March', 'April', 'May',
    'June', 'July', 'August', 'September', 'October', 'November', 'December', 'Maps', 'Places',
]);

// Returns the words of `text` that are capitalized although they should not be.
function wronglyCapitalized(text) {
    const unquoted = text.replace(/'[^']*'/g, ' ').replace(/\{[^}]*\}/g, ' ');
    const words = unquoted.trim().split(/\s+/).filter(Boolean);
    const wrong = [];
    let afterBreak = false;

    words.forEach((word, position) => {
        const core = word.replace(/^[^A-Za-z0-9]+|[^A-Za-z0-9]+$/g, '');
        const start = position === 0 || afterBreak;

        afterBreak = /[:?!]$/.test(word) || ['-', '—', '–', '›', '>'].includes(word);

        if (!core || /[{}@<>/\\=_$%]/.test(word)) {
            return;
        }

        // "Auto-Close": the part after a hyphen is lowercase too, unless it is a proper name.
        core.split('-').forEach((part, index) => {
            const first = index === 0;

            if (first && (start || word.startsWith('(') || word.startsWith('['))) {
                return;
            }

            // An acronym or a word with inner capitals (AI, MCP, GitHub, WebMCP), a number or the pronoun "I" keeps its capitals.
            if (part.length < 2 || /[A-Z]/.test(part.slice(1)) || /^[0-9]/.test(part)) {
                return;
            }

            if (/^[A-Z]/.test(part) && !properNames.has(part)) {
                wrong.push(part);
            }
        });
    });

    return wrong;
}

// Sentences, long tooltips and screen-reader hints are not labels.
function isLabel(text, wordLimit) {
    const words = text.trim().split(/\s+/).filter(Boolean);

    return /[A-Za-z]/.test(text)
        && !/^\s*\(/.test(text)
        && !/[.!?]\s*$/.test(text.trim())
        && words.length <= wordLimit
        && !/[.,;:?!]/.test(text.replace(/:\s*\{\d+\}$/, ''));
}

// The localized literals of the breadcrumb title attribute, the breadcrumb items and the visible text of buttons.
const localized = /\b[TS]\[\s*"((?:[^"\\]|\\.)*)"/g;

function candidates(text) {
    const found = [];
    const add = (kind, source, wordLimit) => {
        for (const match of source.matchAll(localized)) {
            if (isLabel(match[1], wordLimit)) {
                found.push({ kind, text: match[1] });
            }
        }
    };

    for (const [, attributes] of text.matchAll(/<breadcrumb\s([^>]*?)>/g)) {
        add('breadcrumb title', /\btitle="([^"]*(?:"[^"]*")*[^"]*)"/.exec(attributes)?.[0] ?? '', 6);
    }

    for (const [, content] of text.matchAll(/<breadcrumb-item\b[^>]*>([^<]*)<\/breadcrumb-item>/g)) {
        add('breadcrumb item', content, 6);
    }

    // The confirmation dialog of a button or link: its title and its two buttons (the message is a sentence).
    for (const [, label] of text.matchAll(/\bdata-(?:title|ok-text|cancel-text)="(@T\[[^"]*"[^"]*")/g)) {
        add('confirmation dialog', label, 6);
    }

    for (const [, column] of text.matchAll(/<admin-list-column\b[^>]*?\btitle="(@T\[[^"]*"[^"]*")/g)) {
        add('list column', column, 6);
    }

    for (const [, name] of text.matchAll(/\.(?:Card|Tab|Column)\(\s*(S\["(?:[^"\\]|\\.)*")/g)) {
        add('card, tab or column name', name, 6);
    }

    // A report's name is its item in the Reports menu and its page title.
    for (const [, name] of text.matchAll(/\bDisplayName\s*\{\s*get;\s*\}\s*=\s*LocalizationSource\.Create<\w+(?:Report|ReportProvider)>\(\s*"((?:[^"\\]|\\.)*)"/g)) {
        add('report name', `S["${name}"`, 8);
    }

    for (const [, name] of text.matchAll(/\bAdd\w*\(\s*"[a-z0-9-]+",\s*LocalizationSource\.Create<\w+ReportCatalog>\(\s*"((?:[^"\\]|\\.)*)"/g)) {
        add('report name', `S["${name}"`, 8);
    }

    // Cards and tabs are named by a LocalizationSource, which keeps its name the same in every culture. The names are
    // the literals the file declares for them, in the files that place shapes in a card or a tab.
    if (/\.(?:Card|Tab)\(/.test(text) || /\b(?:Card|Section|CardShape)\(\s*"/.test(text)) {
        for (const [, name] of text.matchAll(/\bLocalizationSource\s+_\w+\s*=\s*LocalizationSource\.Create(?:<[^>]*>)?\(\s*("(?:[^"\\]|\\.)*")/g)) {
            add('card, tab or column name', `S[${name}]`, 6);
        }
    }

    for (const [, tag, attributes, content] of text.matchAll(/<(button|a)\b([^>]*)>([\s\S]*?)<\/\1>/g)) {
        if (tag === 'button' || /class="[^"]*\b(btn|dropdown-item)\b/.test(attributes)) {
            add('button', content.replace(/<[^>]*>/g, ' '), 6);
        }
    }

    return found;
}

function views() {
    return readdirSync(sourceDirectory, { recursive: true })
        .map(file => String(file))
        .filter(file => (file.endsWith('.cshtml') || file.endsWith('.cs')) && !file.split(sep).some(part => part === 'bin' || part === 'obj' || part === 'node_modules'))
        .map(file => join(sourceDirectory, file))
        .map(path => ({ path, text: readFileSync(path, 'utf8') }));
}

describe('sentence case rules', () => {
    it.each([
        ['Add price list', []],
        ['Back to queue', []],
        ['Sign in with GitHub', []],
        ['Chat: {0}', []],
        ['Chat: New message', []],
        ['Edit content type - {0}', []],
        ['New AI agent platform', []],
        ['Display \'New\' menu', []],
        ['No-show', []],
        ['Add Widget', ['Widget']],
        ['Save Changes', ['Changes']],
        ['Display All Content Types', ['All', 'Content', 'Types']],
        ['Auto-Close tickets', ['Close']],
        ['Manage Stripe Settings', ['Settings']],
    ])('%s has the wrong capitals %j', (text, expected) => {
        expect(wronglyCapitalized(text)).toEqual(expected);
    });
});

describe('page titles, breadcrumb items and buttons', () => {
    const all = views();
    const used = all.flatMap(({ path, text }) => candidates(text).map(candidate => ({ path, ...candidate })));

    it('are found, so the check below is not passing on nothing', () => {
        expect(used.filter(({ kind }) => kind === 'breadcrumb title').length).toBeGreaterThan(500);
        expect(used.filter(({ kind }) => kind === 'breadcrumb item').length).toBeGreaterThan(300);
        expect(used.filter(({ kind }) => kind === 'button').length).toBeGreaterThan(1500);
        expect(used.filter(({ kind }) => kind === 'list column').length).toBeGreaterThan(100);
        expect(used.filter(({ kind }) => kind === 'card, tab or column name').length).toBeGreaterThan(500);
        expect(used.filter(({ kind }) => kind === 'report name').length).toBeGreaterThan(50);
    });

    it('are written in sentence case', () => {
        const wrong = used
            .filter(({ text }) => wronglyCapitalized(text).length > 0)
            .map(({ path, kind, text }) => `${path}: ${kind} "${text}" has capitals on ${wronglyCapitalized(text).join(', ')}`);

        expect(wrong).toEqual([]);
    });
});

// The headings, card headers and action tooltips of the Surveys views are checked too. Other modules join when they
// are checked.
function surveyHeadings(text) {
    const found = [];
    const add = (kind, source) => {
        for (const match of source.matchAll(localized)) {
            if (isLabel(match[1], 8)) {
                found.push({ kind, text: match[1] });
            }
        }
    };

    for (const [, content] of text.matchAll(/<div class="card-header[^"]*"[^>]*>([\s\S]*?)<(?:\/div|div|button|a|span)\b/g)) {
        add('card header', content);
    }

    for (const match of text.matchAll(/<h([1-6])\b[^>]*>([\s\S]*?)<\/h\1>/g)) {
        add('heading', match[2]);
    }

    for (const [, label] of text.matchAll(/<(?:button|a)\b[^>]*?\btitle="(@T\[[^"]*"[^"]*")[^>]*data-(?:survey-command|ranking-up|ranking-down)/g)) {
        add('action tooltip', label);
    }

    for (const [, label] of text.matchAll(/<(?:button|a)\b[^>]*data-(?:survey-command|ranking-up|ranking-down)[^>]*?\btitle="(@T\[[^"]*"[^"]*")/g)) {
        add('action tooltip', label);
    }

    return found;
}

describe('Surveys card headers, headings and action tooltips', () => {
    const surveys = views().filter(({ path }) => path.includes(`CrestApps.OrchardCore.Surveys${sep}Views`));
    const used = surveys.flatMap(({ path, text }) => surveyHeadings(text).map(candidate => ({ path, ...candidate })));

    it('are found, so the check below is not passing on nothing', () => {
        expect(used.filter(({ kind }) => kind === 'card header').length).toBeGreaterThan(30);
        expect(used.filter(({ kind }) => kind === 'heading').length).toBeGreaterThan(10);
        expect(used.filter(({ kind }) => kind === 'action tooltip').length).toBeGreaterThan(5);
    });

    it('are written in sentence case', () => {
        const wrong = used
            .filter(({ text }) => wronglyCapitalized(text).length > 0)
            .map(({ path, kind, text }) => `${path}: ${kind} "${text}" has capitals on ${wronglyCapitalized(text).join(', ')}`);

        expect(wrong).toEqual([]);
    });
});
