import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// The admin's confirm dialog shows the texts of a link or button (data-title, data-message, data-ok-text and
// data-cancel-text, and the data-confirm texts the crestapps-browser script hands it) as text. Razor already encodes a name in an attribute, so encoding it again shows the codes
// ("O&#x27;Brien"), and Html.Raw lets a name end the attribute and add its own.
function views(directory) {
    return readdirSync(directory, { withFileTypes: true }).flatMap(entry => {
        if (entry.isDirectory()) {
            return ['bin', 'obj', 'node_modules', 'wwwroot'].includes(entry.name) ? [] : views(join(directory, entry.name));
        }

        return entry.name.endsWith('.cshtml') ? [join(directory, entry.name)] : [];
    });
}

// The value of an attribute that starts at the index: its closing quote is the first one outside a Razor expression.
function attributeValue(text, start) {
    let depth = 0;

    for (let index = start; index < text.length; index++) {
        const character = text[index];

        if (character === '"') {
            if (depth === 0) {
                return text.slice(start, index);
            }

            for (index++; index < text.length && text[index] !== '"'; index++) {
                if (text[index] === '\\') {
                    index++;
                }
            }
        } else if (depth > 0 ? '([{'.includes(character) : /^@[\w.]*[([]$/.test(text.slice(Math.max(start, text.lastIndexOf('@', index)), index + 1))) {
            depth++;
        } else if (depth > 0 && ')]}'.includes(character)) {
            depth--;
        }
    }

    return text.slice(start);
}

function confirmTexts(text) {
    return [...text.matchAll(/\bdata-(?:title|message|ok-text|cancel-text|confirm(?:-title|-ok|-cancel)?)="/g)].map(match => attributeValue(text, match.index + match[0].length));
}

// Html.Raw, HtmlString and an interpolated text skip the encoding of Razor; the rest does it a second time.
const wrong = value => /\bHtml\.Raw\(|\bHtmlString\(|\bHtmlContentString\(|T\[\$@?"|\.?\b(?:Html)?Encode\(|\bHtmlEncoder\b/.test(value);

describe('the texts of a confirm dialog', () => {
    // Read once while the file is collected: reading every view inside a test runs into its time limit on a busy machine.
    const all = views('src').map(path => ({ path, text: readFileSync(path, 'utf8') }));
    const texts = all.flatMap(({ path, text }) => confirmTexts(text).map(value => ({ path, value })));

    it('are found with their arguments, so the check below is not passing on nothing', () => {
        expect(texts.filter(({ value }) => /^@T\["(?:[^"\\]|\\.)*", .+\]$/.test(value)).length).toBeGreaterThan(20);
    });

    it('are read to the end of the attribute', () => {
        expect(confirmTexts('<a data-title="@T["Delete"]" data-message="@T["Delete \\"{0}\\" (now)?", Html.Encode(names["a"])]" href="x">')).toEqual([
            '@T["Delete"]',
            '@T["Delete \\"{0}\\" (now)?", Html.Encode(names["a"])]',
        ]);
    });

    it('are in quotes, which a plain element needs to keep more than the first word', () => {
        const cut = all.filter(({ text }) => /\sdata-(?:title|message|ok-text|cancel-text|confirm(?:-title|-ok|-cancel)?)=(?!")/.test(text)).map(({ path }) => path);

        expect(cut).toEqual([]);
    });

    it('never encode a name again, or leave it unencoded', () => {
        expect(texts.filter(({ value }) => wrong(value)).map(({ path, value }) => `${path}: ${value}`)).toEqual([]);
    });
});
