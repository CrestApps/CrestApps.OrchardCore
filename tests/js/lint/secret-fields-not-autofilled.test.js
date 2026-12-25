import { readdirSync, readFileSync } from 'node:fs';
import { basename, join } from 'node:path';
import { describe, expect, it } from 'vitest';

// Browsers fill the site's saved sign-in password into a settings page's secret field, and ignore autocomplete="off"
// on a password field when they do. Live, a Telnyx settings save replaced the API key with the administrator's own
// password, Telnyx then refused every soft phone registration ("Could not find any usable credentials"), and nothing
// on the page said the key had changed. "new-password" is the value browsers respect.
function views(directory) {
    return readdirSync(directory, { withFileTypes: true }).flatMap(entry => {
        if (entry.isDirectory()) {
            return ['bin', 'obj', 'node_modules', 'wwwroot'].includes(entry.name) ? [] : views(join(directory, entry.name));
        }

        return entry.name.endsWith('.cshtml') ? [join(directory, entry.name)] : [];
    });
}

describe('secret fields', () => {
    // Each view is read once, here, for every check below.
    const sources = views('src').map(path => ({ path, text: readFileSync(path, 'utf8') }));
    const fields = sources.flatMap(({ path, text }) =>
        [...text.matchAll(/<input\b[^>]*\btype="password"[^>]*>/gs)].map(match => ({ path, tag: match[0] })));

    it('are found, so the check below is not passing on nothing', () => {
        expect(fields.length).toBeGreaterThan(20);
    });

    // The one exception is the user's own sign-in password typed again to confirm who they are (marked
    // data-account-password), where "current-password" lets the browser fill exactly the password it asks for.
    it('are never filled in by the browser', () => {
        const filled = fields
            .filter(({ tag }) => !/\bautocomplete="new-password"/.test(tag))
            .filter(({ tag }) => !(tag.includes('data-account-password') && /\bautocomplete="current-password"/.test(tag)))
            .map(({ path, tag }) => `${path}: ${tag.slice(0, 80)}`);

        expect(filled).toEqual([]);
    });

    // SEC-FE4 d: a secret typed into a type="text" field is shown while it is typed and kept in the browser's form
    // history. A field bound to a property whose name ends in Key, Secret, Token or Password is either a password
    // field or uses the shared secret-input tag helper (CrestApps.OrchardCore.Core), which renders one. Names that end
    // that way but hold no secret are listed here.
    const notSecret = new Set(['LivePublishableKey', 'TestPublishableKey', 'StickyKey', 'Treatment.CallbackDtmfKey']);

    // An IndexNow key is public: the site serves it in a file, so search engines can check who sent them a page.
    const notSecretInView = new Set(['IndexNowSettings.Edit.cshtml: Key']);

    it('bound to a secret-named property are never plain text', () => {
        const plain = sources.flatMap(({ path, text }) =>
            [...text.matchAll(/<input\b[^>]*\basp-for="([\w.]*(?:Key|Secret|Token|Password))"[^>]*>/gs)]
                .filter(match => !notSecret.has(match[1]) && !notSecretInView.has(`${basename(path)}: ${match[1]}`))
                .filter(match => !/\btype="(password|hidden|checkbox)"/.test(match[0]) && !/\bsecret-input\b/.test(match[0]))
                .map(match => `${path}: ${match[1]}`));

        expect(plain).toEqual([]);
    });

    // A new account's own password, marked data-account-password, is the one field a password manager should offer
    // to save; every other secret is the site's, such as an API key, and is kept away from them.
    it('are skipped by password managers', () => {
        const offered = fields
            .filter(({ tag }) => !tag.includes('data-account-password'))
            .filter(({ tag }) => !tag.includes('data-1p-ignore') || !tag.includes('data-lpignore') || !tag.includes('data-bwignore'))
            .map(({ path }) => path);

        expect(offered).toEqual([]);
    });
});
