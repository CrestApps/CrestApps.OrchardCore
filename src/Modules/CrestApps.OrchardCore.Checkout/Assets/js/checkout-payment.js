/*
 * Drives the payment step of the generic checkout.
 *
 * Payment cannot be a plain form post: an embedded provider needs to confirm the card in the browser with a
 * client secret, and a hosted one needs a redirect. So the page starts the payment on the server, hands
 * control to the selected provider's own handler, and then polls the server until it reports the checkout
 * settled. Providers register a handler here instead of this file knowing anything about them.
 */
window.checkoutPayment = (function () {
    'use strict';

    var handlers = {};
    var config = null;

    // Carries a message across the load that shows the page again, such as with a changed total.
    var noticeKey = 'checkout-payment-notice';

    /**
     * Registers a provider handler.
     *
     * @param {string} providerKey The provider's stable key.
     * @param {object} handler An object with two optional async methods:
     *                         prepare(config) runs before the payment is started and returns an object of
     *                         string values to hand the provider on the server (for example a tokenized
     *                         payment method), or false to abort having shown its own error. A recurring
     *                         agreement usually cannot be created without one, and tokenizing in the browser
     *                         is what keeps card details out of this application.
     *                         confirm(step, config) runs after the payment is started. It returns a falsy
     *                         value to abort (having shown its own error), or a truthy value to continue to
     *                         polling. A provider that redirects never returns.
     */
    function register(providerKey, handler) {
        handlers[providerKey] = handler;
    }

    function selectedProviderKey() {
        var checked = document.querySelector('input[name="checkout-payment-method"]:checked');

        return checked ? checked.value : null;
    }

    function showError(message) {
        var element = document.getElementById('checkout-payment-error');

        if (!element) {
            return;
        }

        element.textContent = message || config.genericErrorMessage;
        element.classList.remove('d-none');
    }

    function clearError() {
        var element = document.getElementById('checkout-payment-error');

        if (element) {
            element.textContent = '';
            element.classList.add('d-none');
        }
    }

    function setBusy(busy) {
        var button = document.getElementById('checkout-submit');

        if (!button) {
            return;
        }

        button.disabled = busy;
        button.querySelector('.checkout-submit-label').classList.toggle('d-none', busy);
        button.querySelector('.checkout-submit-busy').classList.toggle('d-none', !busy);
    }

    // Only the selected provider's panel is shown, so the customer never sees card fields for a method they
    // did not choose (and a hidden panel's inputs are never submitted).
    function syncPanels() {
        var key = selectedProviderKey();
        var panels = document.querySelectorAll('[data-checkout-payment-panel]');

        for (var i = 0; i < panels.length; i++) {
            var panel = panels[i];
            panel.classList.toggle('d-none', panel.getAttribute('data-checkout-payment-panel') !== key);
        }

        syncDeferredText();
    }

    // A method that collects nothing now (Pay Later, bank transfer) places the order rather than paying for it, and
    // what the summary shows is due later, so the button and the total say so. The page's own words come back when a
    // method that pays now is chosen again.
    function syncDeferredText() {
        var checked = document.querySelector('input[name="checkout-payment-method"]:checked');
        var deferred = !!checked && checked.getAttribute('data-defers-payment') === 'true';
        var label = document.querySelector('#checkout-submit .checkout-submit-label');

        // The page gives the words on the label itself (data-deferred-text), so the view keeps them out of its script.
        var deferredText = label && (label.getAttribute('data-deferred-text') || config.deferredSubmitLabel);

        if (label && deferredText) {
            if (!label.hasAttribute('data-default-text')) {
                label.setAttribute('data-default-text', label.textContent);
            }

            label.textContent = deferred ? deferredText : label.getAttribute('data-default-text');
        }

        var dueLabels = document.querySelectorAll('[data-checkout-due-label]');

        for (var i = 0; i < dueLabels.length; i++) {
            var dueLabel = dueLabels[i];

            if (!dueLabel.hasAttribute('data-default-text')) {
                dueLabel.setAttribute('data-default-text', dueLabel.textContent);
            }

            dueLabel.textContent = deferred
                ? dueLabel.getAttribute('data-deferred-text') || dueLabel.getAttribute('data-default-text')
                : dueLabel.getAttribute('data-default-text');
        }
    }

    async function postJson(url, body) {
        // A page whose endpoints are antiforgery-protected (an admin page taking a payment for a customer) passes
        // its token here; the storefront endpoints rely on the same-origin check instead and pass nothing.
        var headers = Object.assign({
            'Content-Type': 'application/json',
            'Accept': 'application/json'
        }, config.requestHeaders || {});

        var response = await fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            headers: headers,
            body: JSON.stringify(body || {})
        });

        var payload = null;

        try {
            payload = await response.json();
        } catch (e) {
            // A body that is not JSON is treated as a generic failure below.
        }

        return { ok: response.ok, status: response.status, retryAfter: Number(response.headers.get('Retry-After')) || 0, payload: payload };
    }

    // Loads the page again and has it show a message. It is loaded, not reloaded, because the page may be the answer to a
    // post (applying a code), which a reload would send again. The fragment is left out: with one, such as after the
    // theme's skip link, the browser would only scroll to it.
    function showPageAgain(message) {
        try {
            window.sessionStorage.setItem(noticeKey, message || '');
        } catch (e) {
            // Without storage the page is still shown as it is now.
        }

        window.location.assign(window.location.pathname + window.location.search);
    }

    // Asks the server whether the checkout settled. The provider may still be finalizing, so a pending answer
    // is retried rather than treated as a failure; giving up too early would tell a customer whose payment
    // actually succeeded that it did not.
    async function pollUntilSettled() {
        for (var attempt = 0; attempt < config.maxStatusAttempts; attempt++) {
            var result = await postJson(config.statusEndpoint, {});

            // Polls are limited per network, and buyers behind one address share it. Being told to slow down says nothing
            // about the payment, which may well be taken: wait as asked and ask again.
            if (result.status === 429) {
                await new Promise(function (resolve) { setTimeout(resolve, Math.max(result.retryAfter * 1000, config.statusIntervalMs)); });

                continue;
            }

            if (!result.ok) {
                showError(result.payload && result.payload.errorMessage);

                return false;
            }

            var payload = result.payload || {};

            if (payload.completed) {
                window.location.assign(config.confirmationUrl);

                return true;
            }

            if (payload.status === 'Failed' || payload.status === 'Canceled') {
                showError(payload.errorMessage);

                return false;
            }

            if (payload.status === 'Blocked') {
                // The step is shown again, saying why when there is something to say, such as a payment that was declined.
                showPageAgain(payload.errorMessage);

                return true;
            }

            await new Promise(function (resolve) { setTimeout(resolve, config.statusIntervalMs); });
        }

        // The provider is taking unusually long. The payment is not lost: the reconciliation sweep completes
        // it server-side, so the customer is told to expect confirmation rather than to pay again.
        showError(config.stillProcessingMessage);

        return false;
    }

    var running = false;

    async function pay(event) {
        // A submit that names an action is asking the server to change the step, not to take a payment.
        // Applying a promotion code is one of those: swallowing it here would drop the code silently and
        // charge the customer full price.
        var submitter = event.submitter;

        if (submitter && submitter.name === 'checkout-action') {
            return;
        }

        event.preventDefault();

        await run(selectedProviderKey());
    }

    // Takes the payment with the given provider. It resolves to true once the checkout settled (the page is then
    // on its way to the confirmation), and to false when the payment did not go through, having shown why.
    async function run(providerKey) {
        if (!providerKey) {
            showError(config.selectMethodMessage);

            return false;
        }

        // A second press while a payment is under way must not start another one.
        if (running) {
            return false;
        }

        running = true;
        clearError();
        setBusy(true);

        try {
            var handler = handlers[providerKey];
            var providerData = null;

            if (handler && typeof handler.prepare === 'function') {
                providerData = await handler.prepare(config);

                // A handler that could not produce what it needs has already told the customer why. Starting
                // the payment anyway would create a durable attempt that can never settle.
                if (providerData === false) {
                    return false;
                }
            }

            var begun = await postJson(config.beginEndpoint, {
                providerKey: providerKey,
                returnUrl: config.confirmationUrl,
                cancelUrl: config.cancelUrl,
                providerData: providerData || undefined
            });

            if (!begun.ok) {
                // The total changed, such as a promotion code that ran out: the page is loaded again with the new
                // total, and the message.
                if (begun.payload && begun.payload.invoiceChanged) {
                    showPageAgain(begun.payload.errorMessage);

                    return false;
                }

                showError(begun.payload && begun.payload.errorMessage);

                return false;
            }

            var steps = (begun.payload && begun.payload.steps) || [];

            for (var i = 0; i < steps.length; i++) {
                var step = steps[i];

                if (step.redirectUrl) {
                    window.location.assign(step.redirectUrl);

                    return true;
                }

                if (step.requiresAction && handler && typeof handler.confirm === 'function') {
                    var confirmed = await handler.confirm(step, config);

                    if (!confirmed) {
                        return false;
                    }
                }
            }

            return await pollUntilSettled();
        } catch (e) {
            showError(null);

            return false;
        } finally {
            running = false;
            setBusy(false);
        }
    }

    /**
     * Takes the payment with the given provider without the form being submitted, for a provider whose own
     * button starts the payment (a wallet such as Apple Pay or Google Pay). The provider is selected first so
     * its panel stays the one shown.
     *
     * @param {string} providerKey The provider's stable key.
     * @returns {Promise<boolean>} True once the checkout settled; false when the payment did not go through.
     */
    function submit(providerKey) {
        var radio = document.querySelector('input[name="checkout-payment-method"][value="' + providerKey + '"]');

        if (radio && !radio.checked) {
            radio.checked = true;
            syncPanels();
        }

        return run(providerKey);
    }

    function initialize(options) {
        config = Object.assign({
            statusIntervalMs: 2000,
            maxStatusAttempts: 30,
            genericErrorMessage: 'Your payment could not be completed. Please try again.',
            selectMethodMessage: 'Please choose a payment method.',
            deferredSubmitLabel: 'Place order',
            stillProcessingMessage: 'Your payment is still being processed. You will receive a confirmation once it completes.'
        }, options || {});

        var radios = document.querySelectorAll('input[name="checkout-payment-method"]');

        for (var i = 0; i < radios.length; i++) {
            radios[i].addEventListener('change', syncPanels);
        }

        syncPanels();

        var form = document.getElementById('checkout-form');

        if (form) {
            form.addEventListener('submit', pay);
        }

        showNotice();
    }

    // Shows the message a reload carried, such as why the total changed, once.
    function showNotice() {
        var notice;

        try {
            notice = window.sessionStorage.getItem(noticeKey);
            window.sessionStorage.removeItem(noticeKey);
        } catch (e) {
            return;
        }

        if (notice) {
            showError(notice);
        }
    }

    return {
        initialize: initialize,
        register: register,
        submit: submit
    };
})();
