import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// TheAdmin opens its confirmation dialog for a control marked data-url-af="RemoveUrl". On OK it follows a link's href,
// posting it with the antiforgery token when the link is also marked UnsafeUrl, or submits the button's own form
// without the button. A <button> marked "RemoveUrl UnsafeUrl" is stopped and never posts, and a button that relies on
// formaction or form="..." posts the wrong action. The professional services end-to-end run found an agreement's Activate button that
// did nothing at all. Such a control is a link: <a href="..." class="btn" data-url-af="RemoveUrl UnsafeUrl">.
function views(directory) {
    return readdirSync(directory, { withFileTypes: true }).flatMap(entry => {
        if (entry.isDirectory()) {
            return ['bin', 'obj', 'node_modules', 'wwwroot'].includes(entry.name) ? [] : views(join(directory, entry.name));
        }

        return entry.name.endsWith('.cshtml') ? [join(directory, entry.name)] : [];
    });
}

describe('admin confirmation buttons', () => {
    const buttons = views('src').flatMap(path =>
        [...readFileSync(path, 'utf8').matchAll(/<button\b[^>]*>/gs)]
            .filter(match => /\bdata-url-af="[^"]*\bRemoveUrl\b/.test(match[0]))
            .map(match => ({ path, tag: match[0] })));

    it('are found, so the checks below are not passing on nothing', () => {
        expect(buttons.length).toBeGreaterThan(5);
    });

    it('are never also marked UnsafeUrl', () => {
        const stopped = buttons
            .filter(({ tag }) => /\bdata-url-af="[^"]*\bUnsafeUrl\b/.test(tag))
            .map(({ path, tag }) => `${path}: ${tag.replace(/\s+/g, ' ').slice(0, 120)}`);

        expect(stopped).toEqual([]);
    });

    it('post their own form', () => {
        const misrouted = buttons
            .filter(({ tag }) => /\s(formaction|asp-formaction|form)=/.test(tag))
            .map(({ path, tag }) => `${path}: ${tag.replace(/\s+/g, ' ').slice(0, 120)}`);

        expect(misrouted).toEqual([]);
    });
});
