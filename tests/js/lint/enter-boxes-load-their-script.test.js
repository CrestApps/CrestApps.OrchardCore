import { readdirSync, readFileSync } from 'node:fs';
import { join, sep } from 'node:path';
import { describe, expect, it } from 'vitest';

// <div data-enter-box> makes Enter in its field press its own submit button (crestapps-browser). Without the script, or
// without a submit button in the box, Enter presses the form's first button again without a word: in the checkout that is
// "Pay now", which took the full price and dropped the code the shopper had typed.
const modulesDirectory = join('src', 'Modules');

const views = readdirSync(modulesDirectory, { recursive: true })
    .map(file => String(file))
    .filter(file => file.endsWith('.cshtml') && !file.split(sep).some(part => part === 'bin' || part === 'obj'))
    .map(file => ({ name: file.split(sep).join('/'), text: readFileSync(join(modulesDirectory, file), 'utf8') }));

describe('data-enter-box', () => {
    const boxes = views.filter(({ text }) => /<\w+[^>]*\sdata-enter-box\b/.test(text));

    it('is on the boxes of the promotion code and of the gift card', () => {
        expect(boxes.map(({ name }) => name)).toEqual(expect.arrayContaining([
            'CrestApps.OrchardCore.Checkout/Views/CheckoutCoupon.cshtml',
            'CrestApps.OrchardCore.Orders/Views/CheckoutGiftCard.cshtml',
        ]));
    });

    it('comes with its script and a submit button', () => {
        const offenders = boxes
            .filter(({ text }) => !text.includes('<script asp-name="crestapps-browser" at="Foot"></script>')
                || !/\sdata-enter-box\b[\s\S]*?<button type="submit"/.test(text))
            .map(({ name }) => name);

        expect(offenders).toEqual([]);
    });
});
