import { describe, expect, it, vi } from 'vitest';

import {
    handleRemoteCallControl,
    remoteClaimDelay,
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

    it('runs on the phone with the audio, whichever asked first', async () => {
        vi.useFakeTimers();

        try {
            const laptopAtHome = phone();
            const office = phone();
            const claim = server();
            const request = { id: 'r1', action: 'transfer', target: '204', isExtension: true, mode: 'warm' };
            const handled = [
                handleRemoteCallControl(request, laptopAtHome, claim, remoteClaimDelay({ hasAudio: false, visible: true })),
                handleRemoteCallControl(request, office, claim, remoteClaimDelay({ hasAudio: true, visible: false })),
            ];

            await vi.runAllTimersAsync();
            await Promise.all(handled);

            expect(office.transfer).toHaveBeenCalledWith('204', true, true);
            expect(laptopAtHome.transfer).not.toHaveBeenCalled();
        } finally {
            vi.useRealTimers();
        }
    });

    it('does not claim once the call is gone while it waited', async () => {
        let hasCall = true;
        const tab = { ...phone(), hasCall: () => hasCall };
        const claim = server();
        const handled = handleRemoteCallControl({ id: 'r1', action: 'digits', digits: '1' }, tab, claim, 5);

        hasCall = false;
        await handled;

        expect(claim).not.toHaveBeenCalled();
    });

    it('asks a phone in view before one that is not, when no browser has the audio', () => {
        expect(remoteClaimDelay({ hasAudio: false, visible: true })).toBeLessThan(remoteClaimDelay({ hasAudio: false, visible: false }));
    });

    it('holds the call in every tab without a claim', async () => {
        const tabs = [phone(), phone()];
        const claim = server();

        await Promise.all(tabs.map(tab => handleRemoteCallControl({ id: 'r1', action: 'hold' }, tab, claim)));

        tabs.forEach(tab => expect(tab.hold).toHaveBeenCalledOnce());
        expect(claim).not.toHaveBeenCalled();
    });
});
