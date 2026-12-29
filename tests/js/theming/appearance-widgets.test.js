import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { beforeEach, describe, expect, it, vi } from 'vitest';

const script = readFileSync(join('src', 'Modules', 'CrestApps.OrchardCore.ThemeDesigner', 'Assets', 'js', 'appearance-widgets.js'), 'utf8');

describe('dragging a widget of an appearance profile', () => {
    const settle = () => new Promise(resolve => { setTimeout(resolve, 0); });
    let drag;
    let responses;
    let rows;
    let summary;
    let notices;

    const createRow = (itemId, ...childNodes) => ({ dataset: { itemId }, childNodes, replaceChildren: vi.fn() });
    const createZone = name => ({ closest: () => ({ dataset: { appearanceZone: name } }) });

    beforeEach(() => {
        rows = [createRow('banner', 'Changed since published'), createRow('hours', 'Changed since published')];
        summary = { replaceWith: vi.fn() };
        notices = {
            '[data-appearance-moved]': { classList: { add: vi.fn(), remove: vi.fn() } },
            '[data-appearance-move-failed]': { classList: { add: vi.fn(), remove: vi.fn() } },
        };

        const zones = {
            dataset: { moveUrl: '/move' },
            querySelector: () => ({ value: 'token' }),
            querySelectorAll: selector => (selector === '[data-item-id]' ? rows : [createZone('Header')]),
        };

        // The page as the server renders it after the move: the banner is as it was published again.
        const page = {
            querySelector: selector => (selector === '[data-appearance-profile-summary]' ? 'summary' : null),
            querySelectorAll: () => [createRow('banner', 'Edit'), createRow('hours', 'Changed since published')],
        };

        responses = { '/move': { ok: true }, '/widgets': { ok: true, text: () => Promise.resolve('page') } };
        vi.stubGlobal('fetch', vi.fn(url => Promise.resolve(responses[url])));
        vi.stubGlobal('DOMParser', class { parseFromString() { return page; } });
        vi.stubGlobal('window', { location: { href: '/widgets' }, Sortable: { create: (_, options) => { drag = options.onEnd; } } });
        vi.stubGlobal('document', {
            adoptNode: node => node,
            querySelector: selector => notices[selector]
                ?? (selector === '[data-appearance-zones]' ? zones : selector === '[data-appearance-profile-summary]' ? summary : { addEventListener: () => {} }),
        });

        new Function(script)();
    });

    it('shows how each widget differs from what is published', async () => {
        drag({ item: rows[0], from: createZone('Footer'), to: createZone('Header'), oldIndex: 0, newIndex: 0 });
        await settle();

        expect(summary.replaceWith).toHaveBeenCalledWith('summary');
        expect(rows[0].replaceChildren).toHaveBeenCalledWith('Edit');
        expect(rows[1].replaceChildren).toHaveBeenCalledWith('Changed since published');
    });

    it('leaves the page alone when the move is refused', async () => {
        responses['/move'] = { ok: false, status: 409 };

        drag({ item: rows[0], from: createZone('Footer'), to: createZone('Header'), oldIndex: 0, newIndex: 0 });
        await settle();

        expect(rows[0].replaceChildren).not.toHaveBeenCalled();
        expect(notices['[data-appearance-move-failed]'].classList.remove).toHaveBeenCalledWith('d-none');
    });
});
