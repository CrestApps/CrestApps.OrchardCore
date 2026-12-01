import { describe, expect, it } from 'vitest';

import {
    composerDraftKey,
    createLeaveGuard,
} from '../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging/Assets/js/shared/messaging-state.js';

// The contact center bar opens a call's record while the agent is typing a reply. Until the record's page arrives the
// conversation stays on screen, and an Enter pressed then posted the half-written reply. The composer sends nothing
// while the page is leaving.
describe('createLeaveGuard', () => {
    function clockAt(start) {
        const clock = { now: start };

        return { clock, read: () => clock.now };
    }

    it('lets the composer send while the page is not leaving', () => {
        const guard = createLeaveGuard(10000, () => 0);

        expect(guard.isLeaving()).toBe(false);
    });

    it('holds every send once the page starts to leave', () => {
        const { clock, read } = clockAt(1000);
        const guard = createLeaveGuard(10000, read);

        guard.arm();
        clock.now = 1500;

        expect(guard.isLeaving()).toBe(true);
    });

    it('lifts by itself when the agent chose to stay on the page', () => {
        const { clock, read } = clockAt(1000);
        const guard = createLeaveGuard(10000, read);

        guard.arm();
        clock.now = 11000;

        expect(guard.isLeaving()).toBe(false);
    });

    it('lifts when the page comes back from the back-forward cache', () => {
        const guard = createLeaveGuard(10000, () => 0);

        guard.arm();
        guard.reset();

        expect(guard.isLeaving()).toBe(false);
    });
});

// A kept reply must only ever return to the conversation it was written for, never to another customer's composer.
describe('composerDraftKey', () => {
    it('names the conversation', () => {
        expect(composerDraftKey('abc')).toBe('crestapps-messaging-draft:abc');
    });

    it('differs between conversations', () => {
        expect(composerDraftKey('a')).not.toBe(composerDraftKey('b'));
    });

    it('keeps nothing without a conversation', () => {
        expect(composerDraftKey(null)).toBeNull();
        expect(composerDraftKey('')).toBeNull();
    });
});
