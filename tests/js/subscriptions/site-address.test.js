// @vitest-environment node
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { JSDOM } from 'jsdom';
import { describe, expect, it } from 'vitest';

// The new-site step of a store whose sites are child tenants: the address follows the name until the buyer types their own.
const script = readFileSync(join('src', 'Modules', 'CrestApps.OrchardCore.Subscriptions', 'Assets', 'js', 'site-address.js'), 'utf8');

describe('the address of a new site', () => {
    function open(address = '') {
        const { window } = new JSDOM(`<!doctype html><body><input data-site-name><input data-site-address value="${address}"></body>`, { runScripts: 'outside-only' });
        window.eval(script);

        const type = (selector, value) => {
            const input = window.document.querySelector(selector);
            input.value = value;
            input.dispatchEvent(new window.Event('input'));
        };

        return {
            name: value => type('[data-site-name]', value),
            address: value => type('[data-site-address]', value),
            current: () => window.document.querySelector('[data-site-address]').value,
        };
    }

    it.each([
        ['Riverside Training', 'riverside-training'],
        ['  Élan & Söhne, Ltd. ', 'elan-sohne-ltd'],
        ['日本語', ''],
        ['a'.repeat(39) + ' b', 'a'.repeat(39)],
    ])('is suggested from %s', (name, expected) => {
        const step = open();

        step.name(name);

        expect(step.current()).toBe(expected);
    });

    it('stays as the buyer typed it, until they empty it', () => {
        const step = open();

        step.address('mine');
        step.name('Riverside');
        expect(step.current()).toBe('mine');

        step.address('');
        step.name('Riverside Training');
        expect(step.current()).toBe('riverside-training');
    });

    it('stays as it was saved', () => {
        const step = open('saved');

        step.name('Riverside');

        expect(step.current()).toBe('saved');
    });
});
