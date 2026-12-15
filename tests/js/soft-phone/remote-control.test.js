import { describe, expect, it, vi } from 'vitest';

import {
    handleRemoteCallControl,
} from '../../../src/Modules/CrestApps.OrchardCore.Telephony/Assets/js/soft-phone/remote-control.js';

function phone(hasCall = true) {
    return {
        hasCall: () => hasCall,
        hold: vi.fn(),
        sendDigits: vi.fn(),
        transfer: vi.fn(),
        merge: vi.fn(),
    };
}

// The server gives a request to the first phone that asks for it.
function server() {
    const claimed = new Set();

    return vi.fn(id => {
        if (claimed.has(id)) {
            return Promise.resolve(false);
        }

        claimed.add(id);

        return Promise.resolve(true);
    });
}

describe('handleRemoteCallControl', () => {
    it.each([
        [{ id: 'r1', action: 'digits', digits: '1234' }, 'sendDigits'],
        [{ id: 'r2', action: 'transfer', target: '+15550100' }, 'transfer'],
        [{ id: 'r3', action: 'merge' }, 'merge'],
    ])('runs %o on one phone when several tabs show the call', async (request, handler) => {
        const tabs = [phone(), phone(), phone()];
        const claim = server();

        await Promise.all(tabs.map(tab => handleRemoteCallControl(request, tab, claim)));

        expect(tabs.reduce((count, tab) => count + tab[handler].mock.calls.length, 0)).toBe(1);
    });

    it('leaves the claim to a phone that has the call', async () => {
        const idle = phone(false);
        const busy = phone();
        const claim = server();
        const request = { id: 'r1', action: 'digits', digits: '1' };

        await handleRemoteCallControl(request, idle, claim);
        await handleRemoteCallControl(request, busy, claim);

        expect(idle.sendDigits).not.toHaveBeenCalled();
        expect(busy.sendDigits).toHaveBeenCalledWith('1');
    });

    it('holds the call in every tab without a claim', async () => {
        const tabs = [phone(), phone()];
        const claim = server();

        await Promise.all(tabs.map(tab => handleRemoteCallControl({ id: 'r1', action: 'hold' }, tab, claim)));

        tabs.forEach(tab => expect(tab.hold).toHaveBeenCalledOnce());
        expect(claim).not.toHaveBeenCalled();
    });
});
