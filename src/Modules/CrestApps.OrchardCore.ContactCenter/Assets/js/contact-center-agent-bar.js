/*
 * Contact Center persistent docked agent bar.
 *
 * The bar is injected into the admin chrome on every page for a signed-in agent. It is the CRM-side bridge to
 * the call router while the soft phone runs in a separate window or the browser extension: it keeps a live
 * Contact Center hub connection, so a work assignment made while the agent is anywhere in the CRM still reaches
 * them. It alerts, pops the record, drives disposition, and exposes presence -- all without owning any call
 * media, which stays with the soft phone.
 *
 * It reuses the agent workspace state endpoint and the shared offer/presence/complete endpoints, and depends on
 * the "contact-center-realtime" helper (which itself pulls in "telephony-client" for escapeHtml/formatDuration).
 */
import { coalesceRefresh } from './shared/coalesced-refresh.js';
import { agentStatusLabel, dialPhaseHint, dialPhaseLabel, normalizeDialPhase, showsDialProgress } from './shared/agent-presence.js';
import { readOfferRefusal, showOfferAccepting, withOfferAcceptTimeout } from './shared/offer-actions.js';
import { pageSession } from '../../../CrestApps.OrchardCore.Resources/Assets/js/session/page-session.js';
import { acceptedOfferActivityToOpen, activityToAutoOpen, autoOpenWorkKey, isOfferForUser, readPoppedActivities, rememberPoppedActivity } from './shared/agent-bar-work.js';

(function (window, document) {
    'use strict';

    var escapeHtml = (window.telephonyClient && window.telephonyClient.escapeHtml) || function (value) {
        var div = document.createElement('div');
        div.textContent = value == null ? '' : String(value);
        return div.innerHTML.replace(/"/g, '&quot;').replace(/'/g, '&#39;');
    };

    // No local fallback: a second implementation only ever disagrees with this one, and the one here did - it
    // counted minutes upward past an hour while the shared timer switched to hours, so the same call read
    // "75:03" on the bar and "1:15:03" on the soft phone.
    var formatDuration = (window.telephonyClient || {}).formatDuration;

    // Present a raw destination in a human-readable form. North-American numbers get the familiar grouping; other
    // formats are left untouched so we never mangle an international number we cannot confidently parse.
    function formatPhone(value) {
        if (!value) {
            return '';
        }

        var digits = String(value).replace(/\D/g, '');

        if (digits.length === 11 && digits.charAt(0) === '1') {
            return '+1 (' + digits.slice(1, 4) + ') ' + digits.slice(4, 7) + '-' + digits.slice(7);
        }

        if (digits.length === 10) {
            return '(' + digits.slice(0, 3) + ') ' + digits.slice(3, 6) + '-' + digits.slice(6);
        }

        return String(value);
    }

    function parseConfig(root) {
        var raw = root.getAttribute('data-config');

        if (!raw) {
            return { strings: {} };
        }

        try {
            var config = JSON.parse(raw);
            config.strings = config.strings || {};
            config.dispositions = config.dispositions || [];
            config.reasonCodes = config.reasonCodes || [];
            return config;
        } catch (error) {
            return { strings: {} };
        }
    }

    function parseUtc(value) {
        if (!value) {
            return null;
        }

        var time = Date.parse(value);
        return isNaN(time) ? null : time;
    }

    function post(url, token, payload) {
        var body = new URLSearchParams();

        Object.keys(payload || {}).forEach(function (key) {
            if (payload[key] !== undefined && payload[key] !== null) {
                body.append(key, payload[key]);
            }
        });

        return pageSession().fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            headers: {
                'Content-Type': 'application/x-www-form-urlencoded',
                'RequestVerificationToken': token || ''
            },
            body: body.toString()
        });
    }

    // Screen pop must never destroy unsaved work. Treat the page as unsafe to navigate away from when any form
    // control has been changed from its initial value, so the bar falls back to a sticky "Open activity" prompt
    // the agent clicks instead of yanking them off a half-filled form.
    function isPageDirty() {
        var controls = document.querySelectorAll('input, textarea, select');

        for (var i = 0; i < controls.length; i++) {
            var control = controls[i];
            var type = (control.type || '').toLowerCase();

            if (type === 'hidden' || type === 'submit' || type === 'button' || control.disabled) {
                continue;
            }

            if (type === 'checkbox' || type === 'radio') {
                if (control.checked !== control.defaultChecked) {
                    return true;
                }
            } else if (control.tagName === 'SELECT') {
                for (var o = 0; o < control.options.length; o++) {
                    if (control.options[o].selected !== control.options[o].defaultSelected) {
                        return true;
                    }
                }
            } else if (typeof control.defaultValue === 'string' && control.value !== control.defaultValue) {
                return true;
            }
        }

        return false;
    }

    function resolveSafeSameOriginUrl(candidate) {
        var resolved;

        try {
            resolved = new URL(candidate, window.location.origin);
        } catch (error) {
            return null;
        }

        if (resolved.protocol !== 'http:' && resolved.protocol !== 'https:') {
            return null;
        }

        if (resolved.origin !== window.location.origin) {
            return null;
        }

        return resolved.href;
    }

    function beep() {
        try {
            var Ctx = window.AudioContext || window.webkitAudioContext;

            if (!Ctx) {
                return;
            }

            var ctx = new Ctx();
            var oscillator = ctx.createOscillator();
            var gain = ctx.createGain();
            oscillator.connect(gain);
            gain.connect(ctx.destination);
            oscillator.type = 'sine';
            oscillator.frequency.value = 880;
            gain.gain.setValueAtTime(0.0001, ctx.currentTime);
            gain.gain.exponentialRampToValueAtTime(0.2, ctx.currentTime + 0.02);
            gain.gain.exponentialRampToValueAtTime(0.0001, ctx.currentTime + 0.4);
            oscillator.start();
            oscillator.stop(ctx.currentTime + 0.42);
            oscillator.onended = function () {
                try { ctx.close(); } catch (e) { /* ignore */ }
            };
        } catch (error) {
            /* Audio is a courtesy; never let it break the bar. */
        }
    }

    // The tab's session storage, or null where the browser refuses it.
    function readSessionStorage() {
        try {
            return window.sessionStorage || null;
        } catch (error) {
            return null;
        }
    }

    function init(root) {
        var config = parseConfig(root);
        var strings = config.strings;
        var state = null;
        var serverOffsetMs = 0;
        var activeSignature = null;

        // A refusal whose offer card is already gone (the dialer released the record) is shown on the bar itself until
        // the agent dismisses it, accepts again, or new work arrives.
        var barNotice = null;
        // The real-time connection's last status, drawn again by every render: each one replaces the bar's markup, and
        // the label used to come back empty after the first.
        var connectionStatus = null;
        var lastOfferReservationId = null;

        // The records this tab already opened, kept across the page load each pop causes (shared/agent-bar-work.js).
        var poppedStorage = readSessionStorage();
        var poppedActivityIds = readPoppedActivities(poppedStorage);

        var inner = root.querySelector('[data-cc-agent-bar-inner]');
        var handle = root.querySelector('[data-cc-agent-bar-handle]');
        root.hidden = false;

        // The bar stays out of the way by default: it is collapsed to a small tab the agent clicks to open. A new
        // offer opens it on its own, and so does each call the agent is given that has a record -- a call the dialer
        // connected them to included -- when it connects and again when it ends, so "Complete activity" is in front of
        // them. Tapping off the bar closes it, so an open bar never stands between the agent and the page, and once
        // the work is finished it tucks itself away again.
        var collapsed = true;
        var autoOpenedWorkId = null;

        applyCollapsed();

        if (handle) {
            handle.addEventListener('click', function () { setCollapsed(false); });
        }

        // Tapping anywhere off the bar tucks it away, so an open bar is never a trap in front of the page — the one
        // exception is a ringing offer, which is the moment the bar is the thing that needs answering.
        document.addEventListener('pointerdown', function (event) {
            if (collapsed || (state && state.offer)) {
                return;
            }

            if (root && !root.contains(event.target)) {
                setCollapsed(true);
            }
        }, true);

        function label(key, fallback) {
            return strings[key] || fallback;
        }

        function applyCollapsed() {
            root.classList.toggle('is-collapsed', collapsed);

            if (handle) {
                handle.setAttribute('aria-expanded', collapsed ? 'false' : 'true');
                handle.setAttribute('title', collapsed
                    ? label('expandBar', 'Open the Contact Center bar')
                    : label('collapseBar', 'Hide the Contact Center bar'));
            }

            updateHandleDot();
            updateHandleBadge();
        }

        function setCollapsed(value) {
            if (collapsed === value) {
                return;
            }

            collapsed = value;
            applyCollapsed();
        }

        // Keep the collapsed tab's dot in step with the live presence colour so the agent can read their status
        // without opening the bar.
        function updateHandleDot() {
            if (!handle) {
                return;
            }

            var status = presenceStatus();
            var dot = handle.querySelector('[data-cc-handle-dot]');

            if (dot) {
                dot.className = 'cc-bar__dot is-' + status.toLowerCase();
            }

            // Show the live presence on the collapsed tab instead of a static product name, so a minimized bar
            // still tells the agent their status at a glance.
            var labelEl = handle.querySelector('[data-cc-handle-label]');

            if (labelEl) {
                labelEl.textContent = presenceText();
            }
        }

        // While the bar is closed but there is still work behind it (a call in progress, or a wrap-up waiting to be
        // completed), mark the tab so the agent knows there is something to open it for.
        function updateHandleBadge() {
            var badge = handle ? handle.querySelector('[data-cc-handle-badge]') : null;

            if (badge) {
                badge.classList.toggle('is-visible', collapsed && hasPendingWork());
            }
        }

        function hasPendingWork() {
            return !!(state && (state.offer || state.activeInteraction));
        }

        // Drive the bar open or closed from the work state. A new offer, and each call with a record -- connected, then
        // ended -- opens it once (see shared/agent-bar-work.js), so the agent can still close it. When the bar is fully
        // idle it always returns to the tucked-away default, since there is nothing to show.
        function syncBarState() {
            var workKey = autoOpenWorkKey(state);

            if (workKey) {
                if (workKey !== autoOpenedWorkId) {
                    autoOpenedWorkId = workKey;
                    collapsed = false;
                }
            } else if (!(state && (state.offer || state.activeInteraction || state.pendingDial || state.heldActivity)) && !barNotice) {
                // A refusal the agent has not dismissed keeps the bar open: collapsed, it hid the reason nothing rang.
                autoOpenedWorkId = null;
                collapsed = true;
            }

            applyCollapsed();
        }

        // The agent is on an automatic dial whose record has not been opened in this tab: open it now. The push saying
        // the agent joined the call does the same at once; this is for a page that missed it. A form with unsaved
        // changes is never navigated away from.
        function openConnectedDialActivity() {
            var activityId = activityToAutoOpen(state, poppedActivityIds);

            if (activityId) {
                popActivity(activityId, false);
            }
        }

        // The bar is fixed and horizontally centered entirely in CSS (see contact-center-agent-bar.scss).

        function computeOffset(serverTimeUtc) {
            var serverMs = parseUtc(serverTimeUtc);

            if (serverMs !== null) {
                serverOffsetMs = Date.now() - serverMs;
            }
        }

        function serverNow() {
            return Date.now() - serverOffsetMs;
        }

        // One state fetch at a time: a burst of hub events folds into it (see shared/coalesced-refresh.js).
        var refresh = coalesceRefresh(function () {
            if (!config.stateUrl) {
                return Promise.resolve();
            }

            return pageSession().fetch(config.stateUrl, { credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
                .then(function (response) { return response.ok ? response.json() : null; })
                .then(function (data) {
                    if (data) {
                        render(data);
                    }
                })
                .catch(function () { });
        });

        function completeActivityUrl(activityId) {
            if (!config.completeActivityUrlTemplate || !activityId) {
                return null;
            }

            return resolveSafeSameOriginUrl(
                config.completeActivityUrlTemplate.replace('__activityId__', encodeURIComponent(activityId)));
        }

        // Pop the activity screen. When the page is dirty we never navigate; the caller keeps the sticky prompt so
        // the agent can choose to go when ready.
        function popActivity(activityId, force) {
            var target = completeActivityUrl(activityId);

            if (!target) {
                return false;
            }

            if (!force && isPageDirty()) {
                return false;
            }

            rememberPoppedActivity(poppedStorage, poppedActivityIds, activityId);

            // Already on the record (a second push for the same call): reloading it would throw away what the agent
            // has typed so far.
            if (isCurrentPage(target)) {
                return false;
            }

            // The one line that says why the page changed under the agent, kept by a console set to preserve its log.
            diagnostic('activity-opened', { activityId: String(activityId), forced: !!force });

            window.location.assign(target);
            return true;
        }

        function isCurrentPage(target) {
            try {
                var url = new URL(target, window.location.href);
                return url.pathname === window.location.pathname && url.search === window.location.search;
            } catch (e) {
                return false;
            }
        }

        function render(data) {
            state = data;
            computeOffset(data.serverTimeUtc);
            syncBarState();
            renderBar();
            updateHandleDot();
            tick();
            openConnectedDialActivity();
        }

        // Nothing reaches the agent once their session ended, whatever the last state said. The next one comes with the
        // snapshot after they signed in again.
        function onSessionEnded() {
            setConnectionStatus('signedOut', 'Signed out', 'is-disconnected');

            if (state) {
                state.presence = { status: 'Offline' };
                state.pendingDial = null;

                // Only the presence, so notes the agent is typing in the bar stay.
                var presence = inner ? inner.querySelector('[data-cc-presence]') : null;

                if (presence) {
                    presence.outerHTML = renderPresence('Offline');
                }

                updateHandleDot();
            }
        }

        function wasPopped(activityId) {
            return Object.prototype.hasOwnProperty.call(poppedActivityIds, String(activityId));
        }

        // The signed-in user, as the workspace state names them, or '' until the first state has loaded.
        function ownUserId() {
            return (state && state.userId) || '';
        }

        function presenceStatus() {
            return (state && state.presence && state.presence.status) || 'Offline';
        }

        // Read the same way on every agent screen (see shared/agent-presence.js): a state's own name, a break by its
        // reason, never a reason kept for a break that has not started yet, and -- while the dialer is placing a call for
        // the agent -- Reserved, or what it is doing ("Dialing…", "Screening…") when its profile shows that.
        function presenceText() {
            var current = (state && state.presence) || {};

            return agentStatusLabel(current, state && state.pendingDial, config.presenceLabels);
        }

        // What a live test reads to follow the bar's call card: every push that says the agent's call moved, and every
        // time the card changes the call it shows or its status. Only ids and states are logged, never a number.
        function diagnostic(code, details) {
            if (window.console && typeof window.console.info === 'function') {
                window.console.info('[cc-agent-bar] ' + code, details || {});
            }
        }

        var loggedActiveSignature = null;
        var loggedPendingDialSignature = null;

        // Every time the dialer's progress on a call placed for the agent changes what the bar shows.
        function logPendingDialChange(pendingDial) {
            var signature = pendingDial ? pendingDial.interactionId + ':' + normalizeDialPhase(pendingDial) : 'none';

            if (signature === loggedPendingDialSignature) {
                return;
            }

            loggedPendingDialSignature = signature;
            diagnostic('pending-dial-shown', pendingDial
                ? { interactionId: pendingDial.interactionId, phase: normalizeDialPhase(pendingDial) }
                : { interactionId: null });
        }

        function logActiveChange(active) {
            var signature = active ? active.interactionId + ':' + active.status : 'none';

            if (signature === loggedActiveSignature) {
                return;
            }

            loggedActiveSignature = signature;
            diagnostic('active-interaction-shown', active
                ? { interactionId: active.interactionId, direction: active.direction, status: active.status }
                : { interactionId: null });
        }

        function renderBar() {
            if (!inner || !state) {
                return;
            }

            var status = presenceStatus();
            var reason = state.presence && state.presence.reason;
            var offer = state.offer;
            var active = state.activeInteraction;
            var pendingDial = state.pendingDial;
            var held = state.heldActivity;

            if (barNotice && offer && offer.reservationId !== barNotice.reservationId) {
                barNotice = null;
            }

            var signature = [
                barNotice ? barNotice.message : '',
                status,
                reason || '',
                offer ? offer.reservationId : '',
                active ? active.interactionId + ':' + active.status : '',
                pendingDial ? pendingDial.interactionId + ':' + (showsDialProgress(pendingDial) ? normalizeDialPhase(pendingDial) : 'Waiting') : '',
                held ? held.activityItemId : '',
                isPhoneMissing() ? 'no-phone' : ''
            ].join('|');

            if (signature === activeSignature) {
                return;
            }

            activeSignature = signature;
            logActiveChange(active);
            logPendingDialChange(pendingDial);

            // The bar stacks vertically: a compact top row carries the read-only status chip and the connection
            // tail (headphone), and the work context — the ringing offer, active call, or wrap-up — expands as a
            // full-width block *below* that row rather than being squeezed between the two. The context collapses
            // to nothing when idle, so the bar is just the top row until work arrives.
            inner.innerHTML =
                '<div class="cc-agent-bar__top">' +
                    renderPresence(status) +
                    renderTail() +
                '</div>' +
                renderPhoneMissing() +
                renderBarNotice() +
                '<div class="cc-bar__context" data-cc-context>' + renderContext(offer, active, pendingDial, held) + '</div>';

            bindEvents();
        }

        // Signed in to take calls, and the voice provider says no phone of the agent's is open: every call offered to
        // them would ring nowhere until its window ran out. Unknown (no provider can tell) says nothing.
        function isPhoneMissing() {
            return !!(state && state.isSignedIn && state.phoneOpen === false);
        }

        // The phone page opens in its own tab from the agent's click, so no pop-up blocker stands in the way and the
        // page the agent is working on stays where it is.
        function renderPhoneMissing() {
            if (!isPhoneMissing()) {
                return '';
            }

            var link = config.softPhoneUrl
                ? ' <a class="cc-bar__open-phone" href="' + escapeHtml(config.softPhoneUrl) + '" target="_blank" rel="noopener">' +
                    '<i class="fa-solid fa-phone" aria-hidden="true"></i> ' + escapeHtml(label('openPhone', 'Open the phone')) + '</a>'
                : '';

            return '<div class="cc-bar__no-phone" role="alert" data-cc-no-phone>' +
                escapeHtml(label('noPhoneOpen', 'You are signed in to take calls, but no phone of yours is open, so calls cannot reach you.')) +
                link +
            '</div>';
        }

        function renderBarNotice() {
            if (!barNotice) {
                return '';
            }

            var dismissTitle = label('dismiss', 'Dismiss');

            return '<div class="cc-bar__notice small" role="alert" data-cc-notice>' +
                '<span>' + escapeHtml(barNotice.message) + '</span>' +
                '<button type="button" class="btn-close" data-cc-notice-dismiss title="' + escapeHtml(dismissTitle) + '" aria-label="' + escapeHtml(dismissTitle) + '"></button>' +
            '</div>';
        }

        function showBarNotice(message, reservationId) {
            var next = message ? { message: message, reservationId: reservationId || null } : null;

            if ((barNotice ? barNotice.message : null) === (next ? next.message : null)) {
                barNotice = next;

                return;
            }

            barNotice = next;
            activeSignature = null;

            if (next) {
                collapsed = false;
            }

            syncBarState();
            renderBar();
        }

        // Presence is read-only here: the soft phone is the single place an agent changes their status, so the
        // bar only reflects it (no picker) to avoid two competing status controls.
        function renderPresence(status) {
            return '<div class="cc-bar__presence" data-cc-presence>' +
                '<span class="cc-bar__presence-chip" title="' + escapeHtml(label('presenceReadonly', 'Change your status from the soft phone')) + '">' +
                    '<span class="cc-bar__dot is-' + escapeHtml(status.toLowerCase()) + '"></span>' +
                    '<span class="cc-bar__presence-label">' + escapeHtml(presenceText()) + '</span>' +
                '</span>' +
            '</div>';
        }

        function renderContext(offer, active, pendingDial, held) {
            if (offer) {
                return renderOffer(offer);
            }

            // A direct inbound call carries no CRM activity, so once it ends there is nothing to complete and the
            // bar returns to idle. Only dialer/queue work (which the call router assigned an activity) keeps a
            // "Complete activity" prompt after the call ends.
            if (active && !(isEnded(active) && !active.activityItemId)) {
                return renderActive(active);
            }

            if (pendingDial && normalizeDialPhase(pendingDial)) {
                return renderPendingDial(pendingDial);
            }

            // Work assigned to the agent that no call shows any more -- the call ended long ago, or the site restarted
            // under it -- is still theirs to complete before they are available again, so it stays in reach.
            if (held) {
                return renderHeld(held);
            }

            // Idle renders nothing so the bar shrinks to the status chip; a call/assignment expands it again.
            return '';
        }

        // When work is offered the bar expands into a taller card: a heading with the countdown, then the offer
        // details stacked as labelled rows (method, contact, number, and the queue or campaign), and finally the
        // Dial/Skip (or Accept/Decline) actions along the bottom. The extra room is what lets the bar carry the
        // context an agent needs to decide before dialing, instead of a single cramped line.
        function renderOffer(offer) {
            var preview = offer.kind === 'PreviewDial';
            var contactRaw = offer.customerLabel || '';
            var contact = contactRaw
                ? (/[a-z]/i.test(contactRaw) ? contactRaw : formatPhone(contactRaw))
                : label('unknownCaller', 'Unknown caller');
            var number = offer.customerAddress ? formatPhone(offer.customerAddress) : '';
            var heading = preview ? label('previewDial', 'Preview — review then dial') : label('incomingCall', 'Incoming call');
            var acceptLabel = preview ? label('dial', 'Dial') : label('accept', 'Accept');
            var declineLabel = preview ? label('skip', 'Skip') : label('decline', 'Decline');

            var rows = detailRow(label('method', 'Method'), offerMethodLabel(offer.kind)) +
                detailRow(label('contact', 'Contact'), contact) +
                (number ? detailRow(label('number', 'Number'), number) : '') +
                (offer.queueName ? detailRow(preview ? label('campaign', 'Campaign') : label('queue', 'Queue'), offer.queueName) : '');

            return '<div class="cc-bar__offer is-expanded' + (preview ? ' is-preview' : ' is-ringing') + '" data-cc-offer>' +
                '<div class="cc-bar__offer-head">' + escapeHtml(heading) +
                    '<span class="cc-bar__countdown" data-cc-countdown></span>' +
                '</div>' +
                '<div class="cc-bar__offer-details">' + rows + '</div>' +
                '<div class="cc-bar__offer-actions">' +
                    '<button type="button" class="btn btn-success btn-sm" data-cc-accept><i class="fa-solid fa-phone" aria-hidden="true"></i> ' + escapeHtml(acceptLabel) + '</button>' +
                    '<button type="button" class="btn btn-outline-danger btn-sm" data-cc-decline>' + escapeHtml(declineLabel) + '</button>' +
                '</div>' +
            '</div>';
        }

        function detailRow(labelText, value) {
            if (!value) {
                return '';
            }

            return '<div class="cc-bar__offer-row">' +
                '<span class="cc-bar__offer-label">' + escapeHtml(labelText) + '</span>' +
                '<span class="cc-bar__offer-value">' + escapeHtml(value) + '</span>' +
            '</div>';
        }

        function offerMethodLabel(kind) {
            switch (kind) {
                case 'PreviewDial': return label('previewDialMethod', 'Preview dial');
                case 'AutoDial': return label('autoDialMethod', 'Automatic dial');
                case 'InboundCall': return label('inboundCallMethod', 'Inbound call');
                default: return label('callMethod', 'Call');
            }
        }

        // A live or just-ended call uses the same expanded card shape as an offer: a heading, the call details
        // stacked as labelled rows, and full-width actions along the bottom. Keeping the two states structurally
        // identical means the bar does not reshape itself the moment an offer is accepted, and the details have
        // room to grow vertically rather than being squeezed onto one line.
        function renderActive(active) {
            var inbound = active.direction === 'Inbound';
            // Prefer the contact's name; otherwise show the destination formatted for readability. The server falls
            // back to the raw address as the label when there is no contact, so format any label that is just a
            // number (no letters) and leave real names alone.
            var contactRaw = active.customerLabel || active.customerAddress || '';
            var contact = contactRaw
                ? (/[a-z]/i.test(contactRaw) ? contactRaw : formatPhone(contactRaw))
                : label('unknownCaller', 'Unknown caller');
            var number = active.customerAddress ? formatPhone(active.customerAddress) : '';
            var ended = isEnded(active);

            // A call that ended is offered for completion only when the server says the agent may complete its
            // activity (it sends the completion URL then, as the workspace reads it). Offered regardless, an agent whose
            // record went to someone else, or was finished elsewhere, clicked through to a bare access-denied page.
            var canComplete = !!(active.activityItemId && active.completeUrl);
            var heading = ended
                ? (canComplete ? label('callEnded', 'Call ended — complete the activity') : label('callEndedNoActivity', 'Call ended'))
                : (inbound ? label('inboundCall', 'Inbound call') : label('outboundCall', 'Outbound call'));

            var rows = detailRow(label('direction', 'Direction'), inbound ? label('inbound', 'Inbound') : label('outbound', 'Outbound')) +
                detailRow(label('contact', 'Contact'), contact) +
                (number ? detailRow(label('number', 'Number'), number) : '') +
                (active.queueName ? detailRow(label('queue', 'Queue'), active.queueName) : '') +
                (ended ? '' : detailRow(label('status', 'Status'), active.status));

            // "Complete activity" only appears when the call router assigned a CRM activity (dialer or queue work).
            // The agent never creates an activity or picks a contact from the bar, so a direct inbound call — which
            // has no activity — shows no such button.
            var activityButton = active.activityItemId && (!ended || canComplete)
                ?'<button type="button" class="btn btn-primary btn-sm" data-cc-open-activity="' + escapeHtml(active.activityItemId) + '"><i class="fa-solid fa-up-right-from-square" aria-hidden="true"></i> ' + escapeHtml(ended ? label('completeActivity', 'Complete activity') : label('openActivity', 'Open activity')) + '</button>'
                : '';
            var contactButton = active.contactUrl
                ? '<a class="btn btn-outline-secondary btn-sm" href="' + escapeHtml(active.contactUrl) + '" target="_blank" rel="noopener"><i class="fa-solid fa-address-card" aria-hidden="true"></i> ' + escapeHtml(label('openContact', 'Customer record')) + '</a>'
                : '';
            var actions = contactButton + activityButton;

            return '<div class="cc-bar__offer cc-bar__active is-expanded' + (ended ? ' is-ended' : ' is-connected') + '" data-cc-active>' +
                '<div class="cc-bar__offer-head">' + escapeHtml(heading) +
                    (ended ? '' : '<span class="cc-bar__countdown" data-cc-talk-time>0:00</span>') +
                '</div>' +
                '<div class="cc-bar__offer-details">' + rows + '</div>' +
                (actions ? '<div class="cc-bar__offer-actions">' + actions + '</div>' : '') +
            '</div>';
        }

        // An activity assigned to the agent with no call showing it: the same card as a call that ended, with the one
        // action that lets them go -- completing it.
        function renderHeld(held) {
            var contactRaw = held.customerLabel || '';
            var contact = contactRaw
                ? (/[a-z]/i.test(contactRaw) ? contactRaw : formatPhone(contactRaw))
                : '';
            var rows = (contact ? detailRow(label('contact', 'Contact'), contact) : '') +
                (held.queueName ? detailRow(label('queue', 'Queue'), held.queueName) : '');

            return '<div class="cc-bar__offer cc-bar__active is-expanded is-ended" data-cc-held>' +
                '<div class="cc-bar__offer-head">' + escapeHtml(label('heldActivity', 'Activity to complete')) + '</div>' +
                '<div class="cc-bar__pending-hint">' + escapeHtml(label('heldActivityHint', 'Complete this activity to receive your next one.')) + '</div>' +
                (rows ? '<div class="cc-bar__offer-details">' + rows + '</div>' : '') +
                '<div class="cc-bar__offer-actions">' +
                    '<button type="button" class="btn btn-primary btn-sm" data-cc-open-activity="' + escapeHtml(held.activityItemId) + '"><i class="fa-solid fa-up-right-from-square" aria-hidden="true"></i> ' + escapeHtml(label('completeActivity', 'Complete activity')) + '</button>' +
                '</div>' +
            '</div>';
        }

        // A call the dialer is placing for the agent, before they are on it: that they are waiting for a connected call
        // and for how long -- and, when the dialer profile shows its steps to the agent, who is being called and what
        // the dialer is doing. There is nothing to act on yet -- the record opens, and the card becomes the call, once
        // the agent is connected -- so it has no buttons.
        function renderPendingDial(pendingDial) {
            if (!showsDialProgress(pendingDial)) {
                var waitingHint = dialPhaseHint(pendingDial, config.presenceLabels);

                return '<div class="cc-bar__offer cc-bar__pending-dial is-expanded is-waiting" data-cc-pending-dial="Waiting">' +
                    '<div class="cc-bar__offer-head">' + escapeHtml(dialPhaseLabel(pendingDial, config.presenceLabels)) +
                        '<span class="cc-bar__countdown" data-cc-dial-time></span>' +
                    '</div>' +
                    (waitingHint ? '<div class="cc-bar__pending-hint">' + escapeHtml(waitingHint) + '</div>' : '') +
                    (pendingDial.queueName ? '<div class="cc-bar__offer-details">' + detailRow(label('campaign', 'Campaign'), pendingDial.queueName) + '</div>' : '') +
                '</div>';
            }

            var contactRaw = pendingDial.customerLabel || pendingDial.customerAddress || '';
            var contact = contactRaw
                ? (/[a-z]/i.test(contactRaw) ? contactRaw : formatPhone(contactRaw))
                : label('unknownCaller', 'Unknown caller');
            var number = pendingDial.customerAddress ? formatPhone(pendingDial.customerAddress) : '';
            var phase = normalizeDialPhase(pendingDial);
            var hint = dialPhaseHint(pendingDial, config.presenceLabels);

            var rows = detailRow(label('contact', 'Contact'), contact) +
                (number && number !== contact ? detailRow(label('number', 'Number'), number) : '') +
                (pendingDial.queueName ? detailRow(label('campaign', 'Campaign'), pendingDial.queueName) : '');

            return '<div class="cc-bar__offer cc-bar__pending-dial is-expanded is-' + escapeHtml(phase.toLowerCase()) + '" data-cc-pending-dial="' + escapeHtml(phase) + '">' +
                '<div class="cc-bar__offer-head">' + escapeHtml(dialPhaseLabel(pendingDial, config.presenceLabels)) +
                    '<span class="cc-bar__countdown" data-cc-dial-time></span>' +
                '</div>' +
                (hint ? '<div class="cc-bar__pending-hint">' + escapeHtml(hint) + '</div>' : '') +
                '<div class="cc-bar__offer-details">' + rows + '</div>' +
            '</div>';
        }

        function renderTail() {
            var collapseTitle = label('collapseBar', 'Hide the Contact Center bar');

            return '<div class="cc-bar__tail">' +
                '<span class="' + connectionStatusClass() + '" data-cc-connection role="status" aria-live="polite">' + escapeHtml(connectionStatusText()) + '</span>' +
                (config.workspaceUrl ? '<a class="cc-bar__workspace" href="' + escapeHtml(config.workspaceUrl) + '" title="' + escapeHtml(label('openWorkspace', 'Open full workspace')) + '"><i class="fa-solid fa-headset" aria-hidden="true"></i></a>' : '') +
                '<button type="button" class="cc-bar__collapse" data-cc-collapse title="' + escapeHtml(collapseTitle) + '" aria-label="' + escapeHtml(collapseTitle) + '"><i class="fa-solid fa-chevron-down" aria-hidden="true"></i></button>' +
            '</div>';
        }

        function isEnded(active) {
            return active.status === 'Ended' || active.status === 'Failed';
        }

        function bindEvents() {
            var collapseButton = inner.querySelector('[data-cc-collapse]');
            var noticeDismiss = inner.querySelector('[data-cc-notice-dismiss]');

            if (noticeDismiss) {
                noticeDismiss.addEventListener('click', function () { showBarNotice(null); });
            }

            if (collapseButton) {
                collapseButton.addEventListener('click', function () { setCollapsed(true); });
            }

            var acceptButton = inner.querySelector('[data-cc-accept]');
            var declineButton = inner.querySelector('[data-cc-decline]');

            if (acceptButton && state.offer) {
                acceptButton.addEventListener('click', function () { accept(state.offer.reservationId); });
            }

            if (declineButton && state.offer) {
                declineButton.addEventListener('click', function () { decline(state.offer.reservationId); });
            }

            var openButtons = inner.querySelectorAll('[data-cc-open-activity]');
            Array.prototype.forEach.call(openButtons, function (button) {
                button.addEventListener('click', function () {
                    popActivity(button.getAttribute('data-cc-open-activity'), true);
                });
            });
        }

        function accept(reservationId) {
            if (!config.acceptOfferUrl || !reservationId) {
                return;
            }

            // "Answering..." (or "Dialing...") with a spinner from the first click, every offer button disabled, and an
            // error on the offer if the accept fails or never answers (shared/offer-actions.js).
            var offer = inner.querySelector('[data-cc-offer]');
            var offerState = { preview: !!(state && state.offer && state.offer.kind === 'PreviewDial') };
            var offerLabels = {
                accept: label('accept', 'Accept'), dial: label('dial', 'Dial'),
                answering: label('answering', 'Answering…'), dialing: label('dialing', 'Dialing…')
            };

            showOfferError(null);
            showBarNotice(null);
            showOfferAccepting(offer, { pending: true, preview: offerState.preview }, offerLabels);

            withOfferAcceptTimeout(post(config.acceptOfferUrl, config.antiForgeryToken, { reservationId: reservationId }))
                .then(function (response) {
                    return readOfferRefusal(response).then(function (reason) {
                        return refresh().then(function () {
                            if (response && response.ok === false) {
                                showOfferError(reason || acceptFailedText(), reservationId);
                            }
                        });
                    });
                })
                .catch(function (error) {
                    showOfferError(error && error.offerAcceptTimedOut
                        ? label('acceptTimedOut', 'The call is taking too long to connect. Check your soft phone, then try again.')
                        : acceptFailedText(), reservationId);
                })
                .finally(function () {
                    showOfferAccepting(inner.querySelector('[data-cc-offer]'), { pending: false, preview: offerState.preview }, offerLabels);
                });
        }

        // A call the agent could not answer because they are signed out was not taken by anyone.
        function acceptFailedText() {
            return pageSession().isEnded()
                ? label('acceptSignedOut', 'The call was not answered because your session ended. Sign in again.')
                : label('acceptFailed', 'The call could not be answered. It may have been taken or re-offered.');
        }

        // An accept that failed says so on the offer itself, so the agent knows to act rather than wait. When the offer is
        // already gone -- a preview record the dialer refused is released before the bar refreshes -- it says so on the
        // bar instead; it used to say nothing, and the agent was left clicking Call with nothing ringing.
        function showOfferError(message, reservationId) {
            var offer = inner.querySelector('[data-cc-offer]');
            var existing = offer ? offer.querySelector('[data-cc-offer-error]') : null;

            if (existing) {
                existing.remove();
            }

            if (!offer && message) {
                showBarNotice(message, reservationId);

                return;
            }

            if (offer && message) {
                var error = document.createElement('div');
                error.className = 'cc-bar__offer-error text-danger small';
                error.setAttribute('role', 'alert');
                error.setAttribute('data-cc-offer-error', '');
                error.textContent = message;
                offer.appendChild(error);
            }
        }

        function decline(reservationId) {
            if (!config.declineOfferUrl || !reservationId) {
                return;
            }

            setOfferButtonsDisabled(true);

            post(config.declineOfferUrl, config.antiForgeryToken, { reservationId: reservationId })
                .then(function () { return refresh(); })
                .catch(function () { })
                .finally(function () { setOfferButtonsDisabled(false); });
        }

        function setOfferButtonsDisabled(disabled) {
            var offer = inner.querySelector('[data-cc-offer]');

            if (offer) {
                offer.querySelectorAll('button').forEach(function (button) { button.disabled = disabled; });
            }
        }

        function setConnectionStatus(key, fallback, modifier) {
            connectionStatus = { key: key, fallback: fallback, modifier: modifier };

            var el = inner ? inner.querySelector('[data-cc-connection]') : null;

            if (el) {
                el.textContent = label(key, fallback);
                el.className = connectionStatusClass();
            }
        }

        function connectionStatusClass() {
            return 'cc-bar__conn' + (connectionStatus && connectionStatus.modifier ? ' ' + connectionStatus.modifier : '');
        }

        function connectionStatusText() {
            return connectionStatus ? label(connectionStatus.key, connectionStatus.fallback) : '';
        }

        function tick() {
            if (!state || !inner) {
                return;
            }

            if (state.offer) {
                var countdown = inner.querySelector('[data-cc-countdown]');

                if (countdown) {
                    var expires = parseUtc(state.offer.expiresUtc);
                    var remaining = expires ? Math.round((expires - serverNow()) / 1000) : null;
                    countdown.textContent = remaining !== null && remaining >= 0
                        ? ' · ' + label('respondIn', 'Respond in') + ' ' + remaining + 's'
                        : '';
                }
            }

            if (state.pendingDial && !state.activeInteraction) {
                var dialTime = inner.querySelector('[data-cc-dial-time]');
                var dialedSince = parseUtc(state.pendingDial.startedUtc);

                if (dialTime && dialedSince) {
                    dialTime.textContent = formatDuration(Math.max(0, (serverNow() - dialedSince) / 1000));
                }
            }

            if (state.activeInteraction && !isEnded(state.activeInteraction)) {
                var talk = inner.querySelector('[data-cc-talk-time]');
                var since = parseUtc(state.activeInteraction.answeredUtc) || parseUtc(state.activeInteraction.startedUtc);

                if (talk && since) {
                    talk.textContent = formatDuration((serverNow() - since) / 1000);
                }
            }
        }

        // An offer arrived for this agent. Preview and inbound offers wait for the agent to act (they are rendered
        // by the state refresh with dial/skip or accept/decline). A preview also pops the record so the agent can
        // review before dialing. An auto-paced dial is the dialer's until a customer is connected to the agent, so
        // its offer opens nothing: the record pops from the interaction push that says the agent joined the call.
        function onOfferReceived(notification) {
            if (!notification) {
                refresh();
                return;
            }

            var isNew = notification.reservationId && notification.reservationId !== lastOfferReservationId;
            lastOfferReservationId = notification.reservationId;

            // Beep once the refreshed state still shows the offer: one revoked the moment it was made (the caller
            // hung up as it was presented) never makes a sound.
            var beepFor = notification.kind === 'InboundCall' && isNew ? notification.reservationId : null;

            // Only the agent the record was offered to reviews it: the queue and its supervisors hear of the offer too.
            var shouldPop = notification.autoOpenActivity &&
                notification.activityItemId &&
                isOfferForUser(notification, ownUserId()) &&
                !wasPopped(notification.activityItemId);

            if (shouldPop) {
                // A preview pop yields to a dirty form so the agent does not lose work while reviewing.
                popActivity(notification.activityItemId, false);
            }

            refresh().then(function () {
                if (beepFor && state && state.offer && state.offer.reservationId === beepFor) {
                    beep();
                }
            });
        }

        // The offer was taken. When the agent accepted it, pop the activity so they land on the record for the call
        // they just took (pop-on-answer). An automatic dial is accepted by the dialer before it is placed, so its
        // record waits until the agent is connected. Other revoke reasons (expired, released) just refresh.
        //
        // The same notification reaches everyone signed in to the offer's queue and that queue's supervisors, so the
        // record opens only when it names this agent (shared/agent-bar-work.js): every screen that heard another
        // agent's acceptance used to be taken to that agent's record.
        function onOfferRevoked(notification) {
            var acceptedActivityId = acceptedOfferActivityToOpen(notification, ownUserId());

            diagnostic('offer-revoked', notification ? {
                reservationId: notification.reservationId,
                reason: notification.reason,
                kind: notification.kind,
                own: isOfferForUser(notification, ownUserId()),
                opensActivityId: acceptedActivityId || null
            } : {});

            if (acceptedActivityId) {
                popActivity(acceptedActivityId, false);
            }

            lastOfferReservationId = null;
            refresh();
        }

        if (window.contactCenterRealTime && config.hubUrl) {
            window.contactCenterRealTime.connect({
                hubUrl: config.hubUrl,
                onConnected: function () { setConnectionStatus('connected', 'Connected', 'is-connected'); },
                onReconnecting: function () { setConnectionStatus('reconnecting', 'Reconnecting…', 'is-reconnecting'); },
                onDisconnected: function () { setConnectionStatus('disconnected', 'Disconnected', 'is-disconnected'); },
                onSessionEnded: onSessionEnded,
                onError: function () { setConnectionStatus('disconnected', 'Disconnected', 'is-disconnected'); },
                onSnapshot: refresh,
                onPresenceChanged: refresh,
                onOfferReceived: onOfferReceived,
                onOfferRevoked: onOfferRevoked,
                onQueueStatsChanged: refresh,
                onRecordingStateChanged: refresh,

                // The agent's call rang, connected, was held or ended; the workspace listens for the same push, so the
                // bar and the workspace move together.
                onInteractionChanged: function (notification) {
                    diagnostic('interaction-changed', notification ? {
                        interactionId: notification.interactionId,
                        eventType: notification.eventType,
                        direction: notification.direction,
                        status: notification.status,
                        dialPhase: notification.dialPhase
                    } : {});

                    // The agent was just connected to a call the dialer placed: that, not the dial, is when its record
                    // opens.
                    if (notification && notification.autoOpenActivity && notification.activityItemId &&
                        !wasPopped(notification.activityItemId)) {
                        popActivity(notification.activityItemId, true);
                    }

                    refresh();
                }
            });
        }

        refresh();
        window.setInterval(tick, 1000);

        // Backstop reconciliation: completing an activity happens on the activity screen and does not push a hub
        // event to this bar, so without this the post-call "Complete activity" prompt could linger until the next
        // unrelated event. Re-poll only while an interaction is showing or the agent is on a call (never when idle), so
        // the bar clears itself shortly after the activity is completed or the call ends, and a call whose push was
        // missed still appears, with no polling cost the rest of the time.
        window.setInterval(function () {
            // Also while the agent is told no phone is open, so the warning clears once they open one.
            if (state && (state.activeInteraction || state.pendingDial || state.heldActivity || presenceStatus() === 'Busy' || presenceStatus() === 'Reserved' || isPhoneMissing())) {
                refresh();
            }
        }, 12000);
    }

    function boot() {
        var roots = document.querySelectorAll('[data-cc-agent-bar]');
        Array.prototype.forEach.call(roots, init);
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', boot);
    } else {
        boot();
    }

    window.contactCenterAgentBar = { init: init };
})(window, document);
