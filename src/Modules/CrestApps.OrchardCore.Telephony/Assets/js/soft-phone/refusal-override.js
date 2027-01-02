// @ts-check
/*
 * Placing a call the outbound rules refused, when this person may set the refusal aside and the rules allow it.
 *
 * The phone shows what was refused and asks for a reason. The reason is stored with the decision, for this number and
 * this one call, and then the same request is sent again: the server asks every rule once more and only skips the ones
 * that were set aside. A refusal nobody can set aside (a person who said stop, an emergency number) never gets here,
 * because the server doesn't offer it.
 *
 * Part of the soft phone: an ES module that soft-phone.js, or another of its helpers, imports, and that the unit tests
 * import directly.
 */

var MAXIMUM_REASON_LENGTH = 500;

// The refusal a dial's answer lets this person set aside, as { decisionId, reasons }, or null.
//   url - where the reason is sent; empty when this person may not set a refusal aside
export function readOverridableRefusal(result, url) {
    var reasons = result && Array.isArray(result.overridableReasons) ? result.overridableReasons.filter(Boolean) : [];

    return url && result && result.succeeded === false && result.decisionId && reasons.length
        ? { decisionId: result.decisionId, reasons: reasons }
        : null;
}

// Sends the reason. Resolves null when the refusal is set aside, and what to tell the person otherwise.
//   options - { url, antiForgeryToken, decisionId, reason, failedText, fetch }
export function sendOverride(options) {
    var body = new URLSearchParams();
    var headers = /** @type {Record<string, string>} */ ({ 'Content-Type': 'application/x-www-form-urlencoded', Accept: 'application/json' });

    body.set('decisionId', options.decisionId);
    body.set('reason', options.reason);

    if (options.antiForgeryToken) {
        headers.RequestVerificationToken = options.antiForgeryToken;
    }

    return (options.fetch || fetch)(options.url, {
        method: 'POST',
        headers: headers,
        body: body.toString(),
        credentials: 'same-origin',
        redirect: 'manual'
    }).then(function (response) {
        // A redirect to the sign-in page isn't an answer either.
        if (response.status >= 200 && response.status < 300) {
            return null;
        }

        return Promise.resolve(typeof response.json === 'function' ? response.json() : null)
            .catch(function () { return null; })
            .then(function (problem) { return (problem && problem.detail) || options.failedText; });
    }, function () {
        return options.failedText;
    });
}

// Asks for the reason in a bar inserted into `host` ahead of `options.before` (or at its end). Resolves true once the
// refusal is set aside, and false when the person cancels or presses Escape.
//   options - { title, hint, reasonLabel, reasonRequired, confirmLabel, cancelLabel, reasons, before, send }
//             send(reason) resolves null, or what went wrong
export function askForOverride(host, options) {
    if (!host || !host.ownerDocument) {
        return Promise.resolve(false);
    }

    var doc = host.ownerDocument;
    var id = 'telephony-override-' + Date.now();
    var bar = doc.createElement('form');

    function add(parent, tag, className, text) {
        var element = doc.createElement(tag);

        element.className = className;

        if (text) {
            element.textContent = text;
        }

        parent.appendChild(element);

        return element;
    }

    bar.className = 'telephony-soft-phone__confirm telephony-soft-phone__confirm--form';
    bar.noValidate = true;
    bar.setAttribute('data-telephony-override', '');
    bar.setAttribute('role', 'dialog');
    bar.setAttribute('aria-labelledby', id + '-title');

    add(bar, 'p', 'telephony-soft-phone__confirm-text fw-semibold mb-1', options.title).id = id + '-title';

    var list = add(bar, 'ul', 'small mb-2 ps-3', '');

    options.reasons.forEach(function (reason) {
        add(list, 'li', '', reason);
    });

    var label = /** @type {HTMLLabelElement} */ (add(bar, 'label', 'form-label small mb-1', options.reasonLabel));
    var field = /** @type {HTMLTextAreaElement} */ (add(bar, 'textarea', 'form-control form-control-sm', ''));
    var error = add(bar, 'div', 'invalid-feedback', '');
    var hint = add(bar, 'div', 'form-text small mb-2', options.hint);

    label.htmlFor = field.id = id + '-reason';
    field.rows = 2;
    field.maxLength = MAXIMUM_REASON_LENGTH;
    field.required = true;
    error.id = id + '-error';
    error.setAttribute('role', 'alert');
    hint.id = id + '-hint';
    field.setAttribute('aria-describedby', hint.id + ' ' + error.id);

    var actions = add(bar, 'div', 'telephony-soft-phone__confirm-actions', '');
    var cancel = /** @type {HTMLButtonElement} */ (add(actions, 'button', 'btn btn-sm btn-outline-secondary', options.cancelLabel));
    var confirm = /** @type {HTMLButtonElement} */ (add(actions, 'button', 'btn btn-sm btn-danger', options.confirmLabel));

    cancel.type = 'button';
    cancel.setAttribute('data-telephony-override-cancel', '');
    confirm.type = 'submit';
    confirm.setAttribute('data-telephony-override-accept', '');

    function showProblem(message) {
        error.textContent = message || '';
        field.classList.toggle('is-invalid', !!message);
    }

    return new Promise(function (resolve) {
        function finish(answer) {
            bar.remove();
            resolve(answer);
        }

        cancel.addEventListener('click', function () {
            finish(false);
        });
        bar.addEventListener('keydown', function (event) {
            // The phone's own shortcuts would answer or mute a call with what is typed here.
            event.stopPropagation();

            if (event.key === 'Escape') {
                event.preventDefault();
                finish(false);
            }
        });
        bar.addEventListener('submit', function (event) {
            event.preventDefault();

            var reason = field.value.trim();

            if (!reason) {
                showProblem(options.reasonRequired);
                field.focus();

                return;
            }

            showProblem(null);
            confirm.disabled = true;

            options.send(reason).then(function (problem) {
                if (!problem) {
                    finish(true);

                    return;
                }

                confirm.disabled = false;
                showProblem(problem);
                field.focus();
            });
        });

        if (options.before && options.before.parentNode === host) {
            host.insertBefore(bar, options.before);
        } else {
            host.appendChild(bar);
        }

        field.focus();
    });
}
