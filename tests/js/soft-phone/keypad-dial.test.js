import { describe, expect, it } from 'vitest';

import {
    BRIDGED_DIAL_LEG_CAPABILITY,
    BRIDGE_UNAVAILABLE,
    dialRequest,
    isPhoneUnreachable,
    planKeypadDial,
    sharedMicrophoneEnabled,
} from '../../../src/Modules/CrestApps.OrchardCore.Telephony/Assets/js/soft-phone/keypad-dial.js';

const browserSession = {};

// The server places every call, because it asks the outbound rules first. The phone only says which leg of its own the
// provider can connect the call through.
describe('planKeypadDial', () => {
    it('asks a provider that connects keypad dials to connect this one, naming this phone', () => {
        expect(planKeypadDial({ bridgedDial: true, session: browserSession, credentialId: 'credential-1' })).toBe('bridge');
    });

    it('asks the server for a plain dial in every other case, and never dials itself', () => {
        expect(planKeypadDial({ bridgedDial: false, session: browserSession, credentialId: 'credential-1' })).toBe('server');
        expect(planKeypadDial({ bridgedDial: true, session: browserSession, credentialId: null })).toBe('server');
        expect(planKeypadDial({ bridgedDial: true, session: null, credentialId: 'credential-1' })).toBe('server');
        expect(planKeypadDial()).toBe('server');
    });
});

describe('dialRequest', () => {
    it('sends the number with the credential the phone is registered on', () => {
        expect(dialRequest('+17025550101', { credentialId: 'credential-1', requestKey: 'request-1' })).toEqual({
            to: '+17025550101',
            isExtension: false,
            metadata: { idempotencyKey: 'request-1', softPhoneCredentialId: 'credential-1' },
        });
    });

    it('names no credential when the provider is not asked to ring this phone', () => {
        expect(dialRequest('+17025550101', { requestKey: 'request-1' }).metadata).toEqual({ idempotencyKey: 'request-1' });
    });

    // The server takes the same key twice for one call, so two calls must never share one.
    it('gives every call a key of its own', () => {
        expect(dialRequest('+17025550101').metadata.idempotencyKey).toBeTruthy();
        expect(dialRequest('+17025550101').metadata.idempotencyKey).not.toBe(dialRequest('+17025550101').metadata.idempotencyKey);
    });
});

describe('isPhoneUnreachable', () => {
    it('recognizes the answer that the phone could not be reached and nothing was dialed', () => {
        expect(isPhoneUnreachable({ succeeded: false, errorCode: BRIDGE_UNAVAILABLE })).toBe(true);
    });

    // Offering those again could reach the number twice, or invite the agent to repeat a call the rules refused.
    it('is not about a refused number, or a call the provider may have placed', () => {
        expect(isPhoneUnreachable({ succeeded: false, errorCode: 'not-allowed', error: 'The person asked not to be called.' })).toBe(false);
        expect(isPhoneUnreachable({ succeeded: false, outcomeUnknown: true })).toBe(false);
        expect(isPhoneUnreachable({ succeeded: true, call: { callId: 'agent-leg-1' } })).toBe(false);
        expect(isPhoneUnreachable(null)).toBe(false);
    });

    it('names the capability the server checks for', () => {
        expect(BRIDGED_DIAL_LEG_CAPABILITY).toBe('bridged-dial-leg');
    });
});

// Every call shares the one microphone track. It used to follow whichever call was reported last: holding the call the
// agent had just left muted them on the call they had just resumed.
describe('sharedMicrophoneEnabled', () => {
    it('follows the call the agent is talking on', () => {
        expect(sharedMicrophoneEnabled({ state: 'Connected', isMuted: false }, [])).toBe(true);
        expect(sharedMicrophoneEnabled({ state: 'Connected', isMuted: true }, [])).toBe(false);
    });

    it('stays live when another call is held while the agent talks on a second one', () => {
        const talking = { callId: 'agent-leg-2', state: 'Connected', isMuted: false };

        expect(sharedMicrophoneEnabled({ callId: 'agent-leg-1', state: 'OnHold' }, [talking])).toBe(true);
    });

    it('goes quiet when the only call is held or over', () => {
        expect(sharedMicrophoneEnabled({ state: 'OnHold' }, [])).toBe(false);
        expect(sharedMicrophoneEnabled({ state: 'Disconnected' }, [{ state: 'OnHold', isOnHold: true }])).toBe(false);
        expect(sharedMicrophoneEnabled(null, [])).toBe(false);
    });

    // A browser-audio hold happens here; the server may go on reporting the held call connected.
    it('treats a call the agent holds here as held, whatever the server reports', () => {
        const held = new Set(['agent-leg-1']);
        const isHeld = call => held.has(call.callId);

        expect(sharedMicrophoneEnabled({ callId: 'agent-leg-1', state: 'Connected' }, [], isHeld)).toBe(false);
        expect(sharedMicrophoneEnabled({ callId: 'agent-leg-3', state: 'Disconnected' }, [{ callId: 'agent-leg-1', state: 'Connected' }], isHeld)).toBe(false);
    });

    // The end of a platform call says nothing about a call this browser placed, which uses the same track.
    it('leaves a call placed from this browser its microphone, unless the agent muted it', () => {
        expect(sharedMicrophoneEnabled({ state: 'Disconnected' }, [{ state: 'Connecting', browserOriginated: true }])).toBe(true);
        expect(sharedMicrophoneEnabled({ state: 'Disconnected' }, [{ state: 'Connected', browserOriginated: true, isMuted: true }])).toBe(false);
    });
});
