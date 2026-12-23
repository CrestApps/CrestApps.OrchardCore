import { readdirSync, readFileSync } from 'node:fs';
import { join, sep } from 'node:path';
import { describe, expect, it } from 'vitest';

// @T["..."] writes its text as it is (only its arguments are encoded), and a model value written into a JavaScript
// string is no safer: an apostrophe ends the string, so the handler is a syntax error and the form submits with no
// question asked ("Cancel this order? This can't be undone." did exactly that in English), and a quote in a record's
// title can add script. Text reaches a script through a data-* attribute instead: data-url-af="RemoveUrl" with
// data-title/data-message in the admin, this.dataset.confirm with data-confirm elsewhere.
const modulesDirectory = join('src', 'Modules');

function readViews() {
    return readdirSync(modulesDirectory, { recursive: true })
        .map(file => String(file))
        .filter(file => file.endsWith('.cshtml') && !file.split(sep).some(part => part === 'bin' || part === 'obj'))
        .map(file => join(modulesDirectory, file))
        .map(path => ({ path: path.split(sep).join('/'), text: readFileSync(path, 'utf8') }));
}

// Read once while the file is collected: reading every view takes a few seconds, more while a build runs beside it.
const all = readViews();

function offending(pattern) {
    return all.flatMap(({ path, text }) => text.split(/\r?\n/)
        .map((line, index) => ({ line, number: index + 1 }))
        .filter(({ line }) => pattern.test(line))
        .map(({ line, number }) => `${path}:${number}: ${line.trim()}`));
}

// The end of the Razor expression that starts at the index: '@', an optional name, then its brackets. A bracket inside a
// C# string is not one.
function razorEnd(text, start) {
    let index = start + 1;

    while (/[\w.]/.test(text[index] ?? '')) {
        index++;
    }

    while ('([{'.includes(text[index] ?? ' ')) {
        for (let depth = 0; index < text.length; index++) {
            if (text[index] === '"') {
                for (index++; index < text.length && text[index] !== '"'; index++) {
                    index += text[index] === '\\' ? 1 : 0;
                }
            } else if ('([{'.includes(text[index])) {
                depth++;
            } else if (')]}'.includes(text[index]) && --depth === 0) {
                index++;

                break;
            }
        }

        while (/^[?!]?\.\w/.test(text.slice(index, index + 3))) {
            for (index += 2; /\w/.test(text[index] ?? ''); index++);
        }
    }

    return index;
}

// The texts of the site inside a '...' or "..." string of a script. Comments, regular expressions and template literals
// are skipped; a string ends with its line.
function quotedTexts(script) {
    const found = [];
    let quote = '';

    for (let index = 0; index < script.length; index++) {
        const character = script[index];

        if (character === '@' && /[\w(]/.test(script[index + 1] ?? '')) {
            const end = razorEnd(script, index);
            const expression = script.slice(index, end);

            if ((quote === "'" || quote === '"') && /^@\(?(?:T|S|Localizer)(?:\[|\.Plural\()/.test(expression)) {
                found.push(expression);
            }

            index = Math.max(index, end - 1);
        } else if (character === '\\') {
            index++;
        } else if (quote) {
            quote = character === quote || (character === '\n' && quote !== '`') ? '' : quote;
        } else if (/['"`]/.test(character)) {
            quote = character;
        } else if (script.startsWith('//', index)) {
            index = script.indexOf('\n', index);
        } else if (script.startsWith('/*', index)) {
            index = script.indexOf('*/', index) + 1;
        } else if (character === '/' && /[(,=:[!&|?{};]\s*$/.test(script.slice(Math.max(0, index - 20), index))) {
            index += /^\/(?:[^\\/[\n]|\\.|\[(?:[^\]\\\n]|\\.)*\])+\//.exec(script.slice(index))?.[0].length - 1 || 0;
        }

        if (index < 0) {
            break;
        }
    }

    return found;
}

describe('views', () => {
    it('never put Razor output inside a confirm() string', () => {
        expect(offending(/\bconfirm\((?!this\.)[^;]*?(['\"`])[^'\"`]*@/)).toEqual([]);
    });

    it('never put Razor output inside a JavaScript string in an inline event handler', () => {
        expect(offending(/\son[a-z]+="[^"]*['`]@/)).toEqual([]);
    });

    // An apostrophe in a text of the site, in English or in a translation, ends a '...' string and takes the whole script
    // of the page with it: the voicemail greeting page could not record. @Json.Serialize(T["..."].Value) writes a complete
    // string of its own.
    it('never put a text of the site inside a quoted string of a script', () => {
        const inString = all.flatMap(({ path, text }) => [...text.matchAll(/<script\b(?![^>]*type="text\/(?:template|html))[^>]*>([\s\S]*?)<\/script>/g)]
            .flatMap(([, script]) => quotedTexts(script).map(call => `${path}: ${call}`)));

        expect(inString).toEqual([]);
    });

    it('are read as a script is, so the check above finds a text in a string and nothing else', () => {
        expect(quotedTexts(`
            // Don't look at @T["comment"]
            const a = { b: @Json.Serialize(T["It's"].Value), c: x.replace(/'/g, '&#39;') };
            const d = '@T["single"]', e="@T["double"]", f = 'x' + '@(T["bracket"])', g = "Delete @T["middle"]", h = '@T.Plural(1, "one", "more")';
            const i = \`<b title="@T["template"]">\`;
        `)).toEqual(['@T["single"]', '@T["double"]', '@(T["bracket"])', '@T["middle"]', '@T.Plural(1, "one", "more")']);
    });
});
