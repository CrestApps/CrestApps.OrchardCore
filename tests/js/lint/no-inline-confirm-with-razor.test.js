import { readdirSync, readFileSync } from 'node:fs';
import { join, sep } from 'node:path';
import { describe, expect, it } from 'vitest';

// @T["..."] writes its text as it is (only its arguments are encoded), and a model value written into a JavaScript
// string is no safer: an apostrophe ends the string, so the handler is a syntax error and the form submits with no
// question asked ("Cancel this order? This can't be undone." did exactly that in English), and a quote in a record's
// title can add script. Text reaches a script through a data-* attribute instead: data-url-af="RemoveUrl" with
// data-title/data-message in the admin, data-confirm with the crestapps-browser resource elsewhere.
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

function offending(isWrong) {
    return all.flatMap(({ path, text }) => text.split(/\r?\n/)
        .map((line, index) => ({ line, number: index + 1 }))
        .filter(({ line }) => isWrong(line))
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

// A text of the site, also as one part of an expression.
const siteText = /(?:^@|[^\w.@])(?:T|S|H|Localizer)(?:\[|\.Plural\()/;

// These encode what is in them, a text of the site included.
const encoded = /^@\(?(?:Json|Url)\.|\bJavaScript(?:Encoder|StringEncode)\b/;

// The texts of the site inside a '...' or "..." string of a script. Comments, regular expressions and the text of
// template literals are skipped, and a string ends with its line. Every step moves the index on, also when a comment has
// no end: a check that starts over never fails, it hangs the run.
function quotedTexts(script) {
    const found = [];
    const templates = [];
    let quote = '';

    const after = (end, start) => {
        const index = script.indexOf(end, start + 2);

        return index < 0 ? script.length : index + end.length;
    };

    for (let index = 0; index < script.length;) {
        const character = script[index];

        if (script.startsWith('@*', index)) {
            index = after('*@', index);
        } else if (character === '@' && /[\w(]/.test(script[index + 1] ?? '')) {
            const end = razorEnd(script, index);
            const expression = script.slice(index, end);

            if ((quote === "'" || quote === '"') && siteText.test(expression) && !encoded.test(expression)) {
                found.push(expression);
            }

            index = end;
        } else if (character === '\\') {
            index += 2;
        } else if (quote === '`' && script.startsWith('${', index)) {
            templates.push(0);
            quote = '';
            index += 2;
        } else if (quote) {
            quote = character === quote || (character === '\n' && quote !== '`') ? '' : quote;
            index++;
        } else if (/['"`]/.test(character)) {
            quote = character;
            index++;
        } else if (script.startsWith('//', index)) {
            index = after('\n', index);
        } else if (script.startsWith('/*', index)) {
            index = after('*/', index);
        } else if (character === '/' && /(?:[(,=:[!&|?{};>]|\breturn)\s*$/.test(script.slice(Math.max(0, index - 20), index))) {
            index += /^\/(?:[^\\/[\n]|\\.|\[(?:[^\]\\\n]|\\.)*\])+\//.exec(script.slice(index))?.[0].length ?? 1;
        } else {
            if (templates.length > 0 && character === '}' && templates.at(-1) === 0) {
                templates.pop();
                quote = '`';
            } else if (templates.length > 0 && /[{}]/.test(character)) {
                templates[templates.length - 1] += character === '{' ? 1 : -1;
            }

            index++;
        }
    }

    return found;
}

// Whether a confirm() of the line has Razor output in a string of its own argument. What follows the call is not part of
// it, so its brackets are counted, outside strings only.
function confirmsWithRazor(line) {
    for (const { 0: call, index } of line.matchAll(/\bconfirm\(/g)) {
        let depth = 1;
        let quote = '';

        for (let position = index + call.length; position < line.length && depth > 0; position++) {
            // An escaped character counts as one: \' ends no '...' string, and opens a string of its own in a call that is
            // written inside a longer one.
            const token = line.slice(position, position + (line[position] === '\\' ? 2 : 1));

            position += token.length - 1;

            if (quote) {
                if (token === '@') {
                    return true;
                }

                quote = token === quote ? '' : quote;
            } else if (/^\\?['"`]$/.test(token)) {
                quote = token;
            } else if (/^[()]$/.test(token)) {
                depth += token === '(' ? 1 : -1;
            }
        }
    }

    return false;
}

describe('views', () => {
    it('never put Razor output inside a confirm() string', () => {
        expect(offending(confirmsWithRazor)).toEqual([]);
    });

    it('never put Razor output inside a JavaScript string in an inline event handler', () => {
        expect(offending(line => /\son[a-z]+="[^"]*['`]@/.test(line))).toEqual([]);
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

    it('are read to the end, whatever a script has in it', () => {
        expect(quotedTexts(`
            const a = value => /'/.test(value), b = '@T["after a regex"]';
            @* It's a \` comment *@
            const c = '@(many ? T["one"] : T["other"])', d = '@Html.Raw(T["raw"])', e = '@Url.Action("Edit", new { title = T["x"].Value })' + '@JavaScriptEncoder.Default.Encode(T["x"].Value)' + '@Html.Raw(HttpUtility.JavaScriptStringEncode(T["x"].Value))';
            const f = \`<b>\${ list.map(x => { return '@T["inside a template"]'; }) } it's @T["template"]</b>\`, g = '@H["last"]';
        `)).toEqual(['@T["after a regex"]', '@(many ? T["one"] : T["other"])', '@Html.Raw(T["raw"])', '@T["inside a template"]', '@H["last"]']);
        expect(quotedTexts("return /'/.test(name) || type === 'image/*'; const a = '@T[\"last\"]';")).toEqual(['@T["last"]']);
        expect(quotedTexts('a /* no end')).toEqual([]);
        expect(quotedTexts('// no end')).toEqual([]);
        expect(quotedTexts('@* no end')).toEqual([]);
        expect(quotedTexts("'@T[\"no end")).toEqual(['@T["no end']);
    });

    it('have the argument of confirm() told apart from what follows it', () => {
        const wrong = [
            "return confirm('Delete @Model.Name?')",
            "return confirm('Delete ' + '@Model.Name')",
            "confirm('Don\\'t delete @Model.Name?')",
            "confirm('Delete \\'@Model.Name\\'?')",
            'confirm("Delete \\"@Model.Name\\"?")',
            "confirm(name.trim() + ' @Model.Name')",
            "confirm(format(count) + ' @Model.Name')",
            "confirm(@Json.Serialize(x) + ' @Model.Name')",
            'confirm(`Delete @Model.Name?`)',
            "confirm((many ? 'a' : 'b') + ' @Model.Name')",
            "confirm(document.getElementById('x').value + ' @Model.Name')",
            "onclick=\"return confirm('Delete ' + name.trim() + ' from @Model.Title?')\"",
            "html += '<button onclick=\"return confirm(\\'Delete @Model.Name?\\')\">';",
            'html += "<button onclick=\'return confirm(\\"Delete @Model.Name?\\")\'>";',
        ];
        const right = [
            "html += '<button onclick=\"return confirm(\\'Delete it?\\')\" formaction=\"' + '@Url.Action(\"Delete\")' + '\">';",
            "if (confirm(message)) location.href = '@Url.Action(\"Edit\")';",
            'onclick="return confirm(this.dataset.confirm)" data-confirm="@T["Delete?"]"',
            "confirm(@Json.Serialize(T[\"Delete it?\"].Value)) && post('@Url.Action(\"Delete\")')",
            "confirm('Delete (all) of it?') && post('@Url.Action(\"Delete\")')",
        ];

        expect(wrong.filter(line => !confirmsWithRazor(line))).toEqual([]);
        expect(right.filter(confirmsWithRazor)).toEqual([]);
    });
});
