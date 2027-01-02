// @ts-check
/*
 * Keeping track of the calls that run in the provider SDK alone.
 *
 * A colleague's direct call the agent answered runs entirely in the SDK, so nothing but the SDK tells the phone that it
 * is over. The SDK can drop such a call across a socket reconnect without a word, and the phone then went on showing it.
 * These are the pure decisions that keep every call accounted for:
 *
 *   - per-call state callbacks, keyed by the provider's call id, which deliver the end once and then forget the call;
 *   - which tracked calls the SDK no longer has, so a reconnect can end them instead of leaving them on screen;
 *   - which of the calls on screen still have a live session behind them.
 *
 * Part of the soft phone: an ES module that soft-phone.js, or another of its helpers, imports, and that the unit tests
 * import directly.
 */

// ---- Per-call state callbacks ----

export function createCallNotifiers() {
    return { entries: {} };
}

// Registers the callback that owns a call's state. A call is tracked until its end has been delivered.
export function trackCall(notifiers, callId, notify) {
    if (!notifiers || !callId || typeof notify !== 'function') {
        return false;
    }

    notifiers.entries[callId] = notify;

    return true;
}

export function isCallTracked(notifiers, callId) {
    return !!(notifiers && callId && Object.prototype.hasOwnProperty.call(notifiers.entries, callId));
}

export function trackedCallIds(notifiers) {
    return notifiers ? Object.keys(notifiers.entries) : [];
}

// Hands a soft-phone state ('Ringing', 'Connected', 'Disconnected') to the callback of the call it is about. The end
// is delivered once: the call is forgotten before its callback runs, so a second hang-up notification, or a sweep
// that finds the same call gone, finds nothing left to end. Returns whether a callback was told.
export function deliverCallState(notifiers, callId, stateName) {
    if (!stateName || !isCallTracked(notifiers, callId)) {
        return false;
    }

    var notify = notifiers.entries[callId];

    if (stateName === 'Disconnected') {
        delete notifiers.entries[callId];
    }

    try {
        notify(stateName);
    } catch (error) { /* a failing callback must not stop the others */ }

    return true;
}

// The tracked calls the provider SDK no longer has live: gone from its call registry, or there in a terminal state.
//   sdkCalls   - the SDK's registry of calls by id (Telnyx: client.calls), or null when the client itself is gone.
//   isTerminal - tells a terminal SDK state from a live one.
export function findVanishedCalls(notifiers, sdkCalls, isTerminal) {
    var registry = sdkCalls || {};

    return trackedCallIds(notifiers).filter(function (callId) {
        var call = Object.prototype.hasOwnProperty.call(registry, callId) ? registry[callId] : null;

        return !call || (typeof isTerminal === 'function' && isTerminal(call.state));
    });
}

// Ends every tracked call: the session they ran on is going away. Returns the ids it ended.
export function endAllCalls(notifiers) {
    var callIds = trackedCallIds(notifiers);

    callIds.forEach(function (callId) {
        deliverCallState(notifiers, callId, 'Disconnected');
    });

    return callIds;
}

// ---- The calls on screen ----

// Splits the SDK's own calls the phone shows into those that still have a live session behind them and those
// that do not. A call is kept only while its controller exists and, when the controller can say, reports it live;
// a controller that cannot say (a provider that has no such check) is believed. The rest are gone and must be
// ended, or the phone shows a call that no longer exists. A colleague's call still ringing has no controller until
// it is answered; its ring prompt owns it, so it is kept.
//   calls       - the calls shown, as the phone holds them ({ callId, browserOriginated, browserInbound, state }).
//   controllers - the session controllers by call id.
export function planShownBrowserCalls(calls, controllers) {
    var plan = { keep: [], ended: [] };

    (calls || []).forEach(function (call) {
        if (!call || !call.callId || !call.browserOriginated) {
            return;
        }

        if (call.browserInbound && call.state === 'Ringing') {
            plan.keep.push(call.callId);

            return;
        }

        var controller = controllers ? controllers[call.callId] : null;
        var live = !!controller && (typeof controller.isLive !== 'function' || controller.isLive() !== false);

        (live ? plan.keep : plan.ended).push(call.callId);
    });

    return plan;
}
