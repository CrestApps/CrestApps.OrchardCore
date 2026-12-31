// @vitest-environment node
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { JSDOM, VirtualConsole } from 'jsdom';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');
const script = fs.readFileSync(path.join(repo, 'src/Modules/CrestApps.OrchardCore.Products/Assets/js/product-listing.js'), 'utf8');

const card = product => `<div class="col"><article data-product-card="${product}"><a href="/${product}">${product}</a></article></div>`;
const plainCard = product => `<div class="col"><article><a href="/${product}">${product}</a></article></div>`;

/**
 * A page of a listing with a "Load more" button, as the server renders it.
 */
function listing({ products, number, size, total, brands = [], cardOf = card }) {
    const first = (number - 1) * size + 1;
    const last = first + products.length - 1;
    const more = last < total
        ? `<div data-product-listing-more="load"><a href="/shop?page=${number + 1}" data-product-listing-next>Load more</a></div>`
        : '';

    return `<!doctype html><html><body>
        <div data-product-listing-status="shop"></div>
        <div data-product-listing="shop">
            <p data-product-listing-summary data-first="${first}" data-last="${last}" data-total="${total}" data-template="{0}–{1} of {2}">${first}–${last} of ${total}</p>
            <form action="/shop" data-product-listing-form>
                <input name="price_min" type="number">
                ${brands.map(brand => `<label><input type="checkbox" name="brand" value="${brand}">${brand}</label>`).join('')}
            </form>
            <a href="/shop?view=list" data-product-listing-link>List</a>
            <div class="product-listing-results">${products.map(cardOf).join('')}</div>
            ${more}
            <nav data-product-listing-pages="replaceable" data-page="${number}"></nav>
        </div></body></html>`;
}

describe('"Load more" on a product listing', () => {
    let window;
    let errors;
    let requests;

    // The page as it was opened, and what the server answers from then on, by page number.
    function open(html, answer) {
        const virtualConsole = new VirtualConsole();

        virtualConsole.on('jsdomError', error => errors.push(error.message));
        window = new JSDOM(html, { runScripts: 'outside-only', url: 'https://shop.example/shop', virtualConsole }).window;
        window.matchMedia = () => ({ matches: true });
        window.Element.prototype.scrollIntoView = () => {};
        window.fetch = (url, { signal }) => {
            const address = new window.URL(url, window.location.href);

            requests.push(address.search);

            return new Promise((resolve, reject) => {
                signal.addEventListener('abort', () => reject(new window.DOMException('Left out.', 'AbortError')));
                Promise.resolve(answer(Number(address.searchParams.get('page') ?? 1), address))
                    .then(body => resolve({ ok: true, text: () => Promise.resolve(body) }));
            });
        };
        window.eval(script);
    }

    const cards = () => [...window.document.querySelectorAll('.product-listing-results > *')];
    const products = () => cards().map(item => item.textContent);
    const summary = () => window.document.querySelector('[data-product-listing-summary]').textContent;
    const click = selector => window.document.querySelector(selector).click();
    const settle = () => new Promise(resolve => setTimeout(resolve, 20));

    async function loadMore() {
        click('[data-product-listing-next]');
        await settle();
    }

    beforeEach(() => {
        errors = [];
        requests = [];
    });

    afterEach(() => {
        window.close();
        expect(errors).toEqual([]);
    });

    it('adds the next page below the cards shown', async () => {
        open(
            listing({ products: ['a', 'b'], number: 1, size: 2, total: 3 }),
            number => listing({ products: ['c'], number, size: 2, total: 3 }));
        const shown = cards();

        await loadMore();

        expect(products()).toEqual(['a', 'b', 'c']);
        expect(cards().slice(0, 2)).toEqual(shown);
        expect(summary()).toBe('1–3 of 3');
        expect(requests).toEqual(['?page=2']);
    });

    it('reads the pages again when the total changed, and keeps the cards of the products still there', async () => {
        const pages = { 1: ['a', 'x'], 2: ['b', 'c'] };

        open(
            listing({ products: ['b', 'a', 'gone'], number: 1, size: 3, total: 5 }),
            number => listing({ products: pages[number], number, size: 2, total: 4 }));
        const [b, a] = cards();

        await loadMore();

        expect(products()).toEqual(['a', 'x', 'b', 'c']);
        expect(cards()[0]).toBe(a);
        expect(cards()[2]).toBe(b);
        expect(summary()).toBe('1–4 of 4');
        expect(requests).toEqual(['?page=2', '?page=1', '?page=2']);
    });

    describe('and its filters, when the total changed', () => {
        const brands = () => [...window.document.querySelectorAll('[name="brand"]')].map(input => input.value);

        beforeEach(() => {
            const pages = { 1: ['a', 'x'], 2: ['b'] };

            open(
                listing({ products: ['a', 'b'], number: 1, size: 2, total: 4, brands: ['Contoso', 'Fabrikam'] }),
                number => listing({ products: pages[number], number, size: 2, total: 3, brands: ['Contoso'] }));
        });

        it('shows those of the products read again', async () => {
            await loadMore();

            expect(products()).toEqual(['a', 'x', 'b']);
            expect(brands()).toEqual(['Contoso']);
        });

        it('leaves them alone while the visitor is on one', async () => {
            window.document.querySelector('[name="price_min"]').focus();
            await loadMore();

            expect(products()).toEqual(['a', 'x', 'b']);
            expect(brands()).toEqual(['Contoso', 'Fabrikam']);
            expect(window.document.activeElement.name).toBe('price_min');
        });

        it('leaves them alone while one is picked and not applied, as on a phone', async () => {
            window.matchMedia = () => ({ matches: false });
            window.document.querySelector('[value="Fabrikam"]').checked = true;
            await loadMore();

            expect(products()).toEqual(['a', 'x', 'b']);
            expect(window.document.querySelector('[value="Fabrikam"]').checked).toBe(true);
        });

        it('leaves them alone while a price is typed and not applied', async () => {
            window.document.querySelector('[name="price_min"]').value = '20';
            await loadMore();

            expect(window.document.querySelector('[name="price_min"]').value).toBe('20');
        });
    });

    it('shows a product once when it moved from one page to the next between two reads', async () => {
        const pages = { 1: ['a', 'x'], 2: ['x', 'b'] };

        open(
            listing({ products: ['a', 'b'], number: 1, size: 2, total: 3 }),
            number => listing({ products: pages[number], number, size: 2, total: 4 }));

        await loadMore();

        expect(products()).toEqual(['a', 'x', 'b']);
    });

    it('shows the pages read again when a template of its own leaves the attribute out', async () => {
        const pages = { 1: ['a', 'x'], 2: ['b'] };

        open(
            listing({ products: ['a', 'b'], number: 1, size: 2, total: 4, cardOf: plainCard }),
            number => listing({ products: pages[number], number, size: 2, total: 3, cardOf: plainCard }));

        await loadMore();

        expect(products()).toEqual(['a', 'x', 'b']);
    });

    it('drops the page it is reading when the visitor changes the listing, and starts none meanwhile', async () => {
        let answer;

        open(
            listing({ products: ['a', 'b'], number: 1, size: 2, total: 4 }),
            (number, address) => address.searchParams.has('view')
                ? new Promise(resolve => {
                    answer = () => resolve(listing({ products: ['d', 'c'], number: 1, size: 2, total: 4 }));
                })
                : new Promise(() => {}));

        await loadMore();
        click('[data-product-listing-link]');
        await loadMore();
        answer();
        await settle();

        expect(requests).toEqual(['?page=2', '?view=list']);
        expect(products()).toEqual(['d', 'c']);
        expect(window.location.search).toBe('?view=list');
        expect(window.document.querySelector('[data-product-listing]').hasAttribute('aria-busy')).toBe(false);
    });

    it('looks at each card a few times only, however long the list is', async () => {
        const many = Array.from({ length: 1000 }, (_, index) => `p${index}`);

        open(
            listing({ products: many, number: 1, size: 1000, total: 1002 }),
            number => listing({ products: ['y', 'z'], number, size: 1000, total: 1002 }));
        const { matches } = window.Element.prototype;
        let looks = 0;

        window.Element.prototype.matches = function (selector) {
            looks++;

            return matches.call(this, selector);
        };
        await loadMore();

        expect(cards()).toHaveLength(1002);
        expect(looks).toBeLessThan(5000);
    });
});
