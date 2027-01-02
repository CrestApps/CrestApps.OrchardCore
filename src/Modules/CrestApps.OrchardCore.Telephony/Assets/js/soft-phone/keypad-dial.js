// @ts-check
/*
 * How a number typed on the keypad is placed, and how the phone's one microphone follows several calls at once.
 *
 * The server places every call, because it asks the outbound rules first. A provider that can connect the dial through
 * this phone (TelephonyCapabilities.BridgedDial) rings the browser's own registered credential, which the phone answers
 * without ringing, and dials the number from there, so the call can be transferred and merged. When the provider cannot
 * reach the phone, nothing was dialed: the phone says so and offers to try again. It never dials a number itself.
 *
 * With calls placed that way the phone holds several calls the platform tracks, each on a leg of its own, all sending
 * the same microphone track. The track used to follow whichever call was reported last, so holding one call muted the
 * agent on the call they had just resumed.
 *
 * Part of the soft phone: an ES module that soft-phone.js, or another of its helpers, imports, and that the unit tests
 * import directly.
 */

// Must match CrestApps.OrchardCore.Telephony.TelephonyConstants.
export var BRIDGED_DIAL_LEG_CAPABILITY = 'bridged-dial-leg';
export var BRIDGE_UNAVAILABLE = 'bridge-unavailable';
var SOFT_PHONE_CREDENTIAL_ID = 'softPhoneCredentialId';
var IDEMPOTENCY_KEY = 'idempotencyKey';

// How to place a keypad dial:
//   bridgedDial  - whether the provider connects keypad dials itself (the BridgedDial capability)
//   session      - the browser audio session, or null when the phone has none
//   credentialId - the credential this phone is registered on
// Returns 'bridge' (ask the provider, naming this phone) or 'server' (a plain Dial).
export function planKeypadDial(options) {
    options = options || {};

    return options.bridgedDial && options.session && options.credentialId ? 'bridge' : 'server';
}

// The Dial request for a number.
//   credentialId - the credential of the phone the provider connects the call through, when it does
//   requestKey   - names this one request, so that the same request sent twice is one call
export function dialRequest(number, options) {
    options = options || {};

    var metadata = {};

    metadata[IDEMPOTENCY_KEY] = options.requestKey || newRequestKey();

    if (options.credentialId) {
        metadata[SOFT_PHONE_CREDENTIAL_ID] = options.credentialId;
    }

    return { to: number, isExtension: false, metadata: metadata };
}

// Whether the provider said it could not reach this phone, and so dialed nothing. Any other failure (a refused number,
// a call the provider may have placed) is shown as it is, and isn't offered again.
export function isPhoneUnreachable(result) {
    return !!(result && result.succeeded === false && result.errorCode === BRIDGE_UNAVAILABLE);
}

// A key for one request.
export function newRequestKey() {
    // Only missing where the page isn't served securely.
    return typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
        ? crypto.randomUUID()
        : Date.now().toString(36) + '-' + Math.random().toString(36).slice(2);
}

// Whether the shared microphone track should be live after a report about one call.
//   reported - the call the report is about: { state, isMuted }
//   others   - every other call the phone shows: { state, isMuted, isOnHold, browserOriginated }
//   isHeld   - optional; whether the agent holds a call (a browser-audio hold happens here, not on the server)
// A connected call speaks for itself -- muting it mutes the agent. A call that is held, ringing or over leaves the
// microphone to the others: live while the agent is talking on any of them, or a call this browser placed is up.
export function sharedMicrophoneEnabled(reported, others, isHeld) {
    var held = typeof isHeld === 'function' ? isHeld : function () { return false; };

    if (reported && reported.state === 'Connected' && !reported.isOnHold && !held(reported)) {
        return !reported.isMuted;
    }

    return (others || []).some(function (call) {
        if (!call) {
            return false;
        }

        // A call placed here is muted through its own session, which mutes this same track.
        if (call.browserOriginated) {
            return !call.isMuted;
        }

        return call.state === 'Connected' && !call.isMuted && !call.isOnHold && !held(call);
    });
}
