import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';

const script = readFileSync(join('src', 'Themes', 'CrestApps.OrchardCore.CrestAppsTheme', 'Assets', 'js', 'theme-menus.js'), 'utf8');

describe('the menus of the theme\'s header', () => {
    const listeners = {};
    let menu;
    let toggle;
    let place;

    beforeAll(() => {
        vi.stubGlobal('document', {
            addEventListener: (name, listener) => { listeners[name] = listener; },
            querySelectorAll: () => [menu],
        });
        vi.stubGlobal('window', { innerHeight: 600, addEventListener: (name, listener) => { listeners[name] = listener; } });
        vi.stubGlobal('getComputedStyle', element => ({ position: place.position, marginTop: element.style.marginTop || '2px' }));

        new Function(script)();
    });

    beforeEach(() => {
        place = { position: 'fixed', top: 200, height: 300 };
        menu = {
            style: { marginTop: '' },
            getBoundingClientRect: () => ({ top: place.top, height: place.height }),
        };
        toggle = { closest: () => ({ querySelector: () => menu }) };
    });

    it('leaves a menu that fits below its link where it is', () => {
        listeners['shown.bs.dropdown']({ target: toggle });

        expect(menu.style.marginTop).toBe('');
    });

    it('moves a menu up until its last item is on the screen', () => {
        place.top = 400;

        listeners['shown.bs.dropdown']({ target: toggle });

        // 600 high, 300 for the menu and 8 of space: it starts at 292, which is 108 higher than it did.
        expect(menu.style.marginTop).toBe('-106px');
    });

    it('never moves the top of a tall menu off the screen', () => {
        place.top = 100;
        place.height = 700;

        listeners['shown.bs.dropdown']({ target: toggle });

        expect(menu.style.marginTop).toBe('-90px');
    });

    it('leaves the menus of a wide screen to Bootstrap', () => {
        place.position = 'absolute';
        place.top = 500;

        listeners['shown.bs.dropdown']({ target: toggle });

        expect(menu.style.marginTop).toBe('');
    });

    it('places an open menu again when the screen is turned', () => {
        place.top = 400;

        listeners.resize();

        expect(menu.style.marginTop).toBe('-106px');
    });

    it('ignores the menus outside the header', () => {
        expect(() => listeners['shown.bs.dropdown']({ target: { closest: () => null } })).not.toThrow();
    });
});
