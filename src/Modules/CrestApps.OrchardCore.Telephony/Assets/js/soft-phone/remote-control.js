// A call control asked for from outside the phone: the AI assistant's controlMySoftPhoneCall tool sends it to the
// user's own soft phones as a CallControlRequested message. The phone carries it out on the call it shows, through the
// same commands its own buttons send, so the hub's checks, the transfer target policy and the browser's own hold and
// mute (which some providers only do in the browser) all apply. A phone with no call ignores it.

// Controls that must run once. The request reaches every open tab and device, and each shows the same call: holding or
// muting it twice changes nothing, but digits sent twice are typed twice.
var RUN_ONCE_CONTROLS = ['digits', 'transfer', 'merge'];

// How much longer each phone that is less fit to run such a control waits before it asks for it. Longer than a phone
// needs to hear from the server, so the fitter one has it by then.
var CLAIM_STEP_MS = 750;

// The controls a request may ask for.
export var REMOTE_CALL_CONTROLS = ['hangup', 'hold', 'resume', 'mute', 'unmute', 'digits', 'transfer', 'merge'];

// Reads a request into { action, digits, target, isExtension, warm }, or null when it asks for nothing this phone does.
export function readRemoteCallControl(request) {
    var action = request && request.action ? String(request.action).trim().toLowerCase() : '';

    if (REMOTE_CALL_CONTROLS.indexOf(action) < 0) {
        return null;
    }

    var digits = request.digits ? String(request.digits).replace(/[^0-9*#]/g, '') : '';
    var target = request.target ? String(request.target).trim() : '';

    if ((action === 'digits' && !digits) || (action === 'transfer' && !target)) {
        return null;
    }

    return {
        action: action,
        digits: digits,
        target: target,
        isExtension: !!request.isExtension,
        warm: String(request.mode || '').toLowerCase() === 'warm'
    };
}

// How long this phone leaves a control that must run once to the others before it asks for it, in milliseconds. The
// phone with the call's audio asks at once, because a warm transfer rings back the phone that asked for it; with no
// audio in a browser, the phone the agent is looking at comes first.
//   phone - { hasAudio, visible }.
export function remoteClaimDelay(phone) {
    if (phone && phone.hasAudio) {
        return 0;
    }

    return phone && phone.visible ? CLAIM_STEP_MS : CLAIM_STEP_MS * 2;
}

// Runs a request. A control that must run once runs only when claim(id), which asks the server after claimDelay
// milliseconds, says this phone is the first to claim it; a phone with no call never claims one. Resolves with whether
// a control ran.
export function handleRemoteCallControl(request, handlers, claim, claimDelay) {
    var control = readRemoteCallControl(request);

    if (!control || !handlers || !handlers.hasCall()) {
        return Promise.resolve(false);
    }

    if (RUN_ONCE_CONTROLS.indexOf(control.action) < 0) {
        return Promise.resolve(runRemoteCallControl(control, handlers));
    }

    return new Promise(function (resolve) {
        globalThis.setTimeout(resolve, claimDelay || 0);
    }).then(function () {
        return handlers.hasCall() && claim(request.id);
    }).then(function (claimed) {
        return claimed === true && runRemoteCallControl(control, handlers);
    }).catch(function () {
        return false;
    });
}

// Runs a read request with the phone's own handlers: { hangup, hold, resume, mute, unmute, sendDigits(digits),
// transfer(target, isExtension, warm), merge, hasCall }. Returns whether a control ran.
export function runRemoteCallControl(control, handlers) {
    if (!control || !handlers || !handlers.hasCall()) {
        return false;
    }

    switch (control.action) {
        case 'hangup':
            handlers.hangup();
            return true;
        case 'hold':
            handlers.hold();
            return true;
        case 'resume':
            handlers.resume();
            return true;
        case 'mute':
            handlers.mute();
            return true;
        case 'unmute':
            handlers.unmute();
            return true;
        case 'digits':
            handlers.sendDigits(control.digits);
            return true;
        case 'transfer':
            handlers.transfer(control.target, control.isExtension, control.warm);
            return true;
        case 'merge':
            handlers.merge();
            return true;
        default:
            return false;
    }
}
