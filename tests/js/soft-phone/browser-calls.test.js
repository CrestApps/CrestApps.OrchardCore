import { describe, expect, it } from 'vitest';

import {
    createCallNotifiers,
    deliverCallState,
    endAllCalls,
    findVanishedCalls,
    isCallTracked,
    planShownBrowserCalls,
    trackCall,
    trackedCallIds,
} from '../../../src/Modules/CrestApps.OrchardCore.Telephony/Assets/js/soft-phone/browser-calls.js';

const isTerminal = state => state === 'hangup' || state === 'destroy' || state === 'purge';

function recorder() {
    const states = [];

    return { states, notify: state => states.push(state) };
}

describe('per-call state callbacks', () => {
    // Bug: the adapter kept one callback for "the" outbound call. The agent held a call and dialed another; the second
    // call took the callback over, and when the held call ended nothing told the phone, so it never reported the end.
    it('delivers each call its own states, the held call included', () => {
        const notifiers = createCallNotifiers();
        const held = recorder();
        const second = recorder();
        trackCall(notifiers, 'call-1', held.notify);
        trackCall(notifiers, 'call-2', second.notify);

        deliverCallState(notifiers, 'call-2', 'Connected');
        deliverCallState(notifiers, 'call-1', 'Disconnected');

        expect(held.states).toEqual(['Disconnected']);
        expect(second.states).toEqual(['Connected']);
    });

    it('delivers an end once, however many times the SDK reports it', () => {
        const notifiers = createCallNotifiers();
        const call = recorder();
        trackCall(notifiers, 'call-1', call.notify);

        expect(deliverCallState(notifiers, 'call-1', 'Disconnected')).toBe(true);
        expect(deliverCallState(notifiers, 'call-1', 'Disconnected')).toBe(false);
        expect(deliverCallState(notifiers, 'call-1', 'Connected')).toBe(false);

        expect(call.states).toEqual(['Disconnected']);
        expect(isCallTracked(notifiers, 'call-1')).toBe(false);
    });

    it('forgets the call before its callback runs, so a callback that ends it again finds nothing', () => {
        const notifiers = createCallNotifiers();
        const states = [];
        trackCall(notifiers, 'call-1', state => {
            states.push(state);
            deliverCallState(notifiers, 'call-1', 'Disconnected');
        });

        deliverCallState(notifiers, 'call-1', 'Disconnected');

        expect(states).toEqual(['Disconnected']);
    });

    it('keeps delivering to the other calls when one callback throws', () => {
        const notifiers = createCallNotifiers();
        const other = recorder();
        trackCall(notifiers, 'call-1', () => { throw new Error('broken'); });
        trackCall(notifiers, 'call-2', other.notify);

        expect(endAllCalls(notifiers)).toEqual(['call-1', 'call-2']);
        expect(other.states).toEqual(['Disconnected']);
        expect(trackedCallIds(notifiers)).toEqual([]);
    });

    it('ignores a state for a call nobody tracks, and a callback that is not a function', () => {
        const notifiers = createCallNotifiers();

        expect(trackCall(notifiers, 'call-1', null)).toBe(false);
        expect(deliverCallState(notifiers, 'call-1', 'Disconnected')).toBe(false);
        expect(deliverCallState(notifiers, 'call-1', null)).toBe(false);
    });
});

describe('findVanishedCalls', () => {
    // Bug: the socket dropped and came back without the call, and the SDK never said so. The phone showed the call
    // "In call" long after it was gone.
    it('finds a tracked call the SDK no longer has in its registry', () => {
        const notifiers = createCallNotifiers();
        trackCall(notifiers, 'call-1', () => { });
        trackCall(notifiers, 'call-2', () => { });

        expect(findVanishedCalls(notifiers, { 'call-2': { state: 'active' } }, isTerminal)).toEqual(['call-1']);
    });

    it('finds a tracked call the SDK holds in a terminal state', () => {
        const notifiers = createCallNotifiers();
        trackCall(notifiers, 'call-1', () => { });

        expect(findVanishedCalls(notifiers, { 'call-1': { state: 'hangup' } }, isTerminal)).toEqual(['call-1']);
    });

    // A call the SDK recovered across a reconnect is a new object under the same id: it is still live.
    it('keeps a call the SDK holds live under its id, whatever object carries it', () => {
        const notifiers = createCallNotifiers();
        trackCall(notifiers, 'call-1', () => { });

        expect(findVanishedCalls(notifiers, { 'call-1': { state: 'recovering' } }, isTerminal)).toEqual([]);
    });

    it('treats every call as gone when the SDK has no registry left', () => {
        const notifiers = createCallNotifiers();
        trackCall(notifiers, 'call-1', () => { });

        expect(findVanishedCalls(notifiers, null, isTerminal)).toEqual(['call-1']);
    });
});

describe('planShownBrowserCalls', () => {
    const live = { isLive: () => true };
    const gone = { isLive: () => false };

    it('drops a call whose session says it is gone, and one that has no controller at all', () => {
        const plan = planShownBrowserCalls(
            [
                { callId: 'browser-1', browserOriginated: true, state: 'Connected' },
                { callId: 'browser-2', browserOriginated: true, state: 'OnHold' },
                { callId: 'browser-3', browserOriginated: true, state: 'Connected' },
            ],
            { 'browser-1': live, 'browser-2': gone });

        expect(plan).toEqual({ keep: ['browser-1'], ended: ['browser-2', 'browser-3'] });
    });

    it('believes a controller that cannot say whether its call is live', () => {
        const plan = planShownBrowserCalls(
            [{ callId: 'browser-1', browserOriginated: true, state: 'Connected' }],
            { 'browser-1': { terminate() { } } });

        expect(plan).toEqual({ keep: ['browser-1'], ended: [] });
    });

    // A colleague's call ringing on this phone has no controller until it is answered; the ring prompt owns it.
    it('keeps a colleague call that is still ringing', () => {
        const plan = planShownBrowserCalls(
            [{ callId: 'browser-in-1', browserOriginated: true, browserInbound: true, state: 'Ringing' }],
            {});

        expect(plan).toEqual({ keep: ['browser-in-1'], ended: [] });
    });

    it('leaves the calls the server tracks alone', () => {
        const plan = planShownBrowserCalls([{ callId: 'call-1', state: 'Connected' }], {});

        expect(plan).toEqual({ keep: [], ended: [] });
    });
});
