/*
 * Keeps the Contact Center soft-phone tab and inbound-offer recovery on the real-time hub so queue
 * sign-in/sign-out do not reload the page and a reconnect restores only the still-valid offer.
 */
import { isStandbyEligible } from '../../../CrestApps.OrchardCore.Telephony/Assets/js/soft-phone/predictive-standby.js';
import {
    breakChoiceLabel,
    isOwnOfferNotification,
    isOwnPresence,
    normalizePresenceStatus,
    ownDialHoldReservationId,
    pendingPresenceLabel,
    presenceLabel,
} from './shared/agent-presence.js';
import { supervisorMessageHtml } from './shared/supervisor-actions.js';

(function (window, document) {
    'use strict';

    // A campaign's routing queue is virtual backend plumbing (id prefixed like this). Agents only ever see and
    // manage the campaign, never its queue, so it is hidden from the membership list; signing out of the campaign
    // drops it. Keep this in sync with ContactCenterConstants.CampaignQueue.Prefix on the server.
    var CAMPAIGN_QUEUE_PREFIX = '__campaign-queue__';

    // How the agent's presence reads: see shared/agent-presence.js, imported above.

    // The user this page belongs to, from the hub snapshot. A supervisor's connection also receives every other
    // agent's presence changes, and only this agent's own may relabel the header.
    var ownUserId = null;

    function isCampaignQueue(queueId) {
        return typeof queueId === 'string' && queueId.indexOf(CAMPAIGN_QUEUE_PREFIX) === 0;
    }

    function isBlockingActiveCall(call) {
        if (!call) {
            return false;
        }

        var state = window.telephonyClient.normalizeCallState(call.state);

        var inbound = call.direction === 1 || call.direction === 'Inbound';

        return !inbound &&
            (state === 'Connecting' || state === 'Ringing' || state === 'Connected' || state === 'OnHold');
    }

    function getSelectedValues(select) {
        if (!select) {
            return [];
        }

        return Array.prototype.slice.call(select.options)
            .filter(function (option) { return option.selected && !option.disabled; })
            .map(function (option) { return option.value; });
    }

    function applySelectedValues(select, values) {
        if (!select) {
            return;
        }

        var selected = new Set((values || []).map(function (value) { return String(value); }));

        Array.prototype.forEach.call(select.options, function (option) {
            option.selected = selected.has(option.value);
        });

        refreshMembershipPicker(select);
    }

    function refreshMembershipPicker(select) {
        if (select && window.Selectpicker && typeof window.Selectpicker.getInstance === 'function') {
            var selectpicker = window.Selectpicker.getInstance(select);

            if (selectpicker) {
                selectpicker.refresh();
            }

            return;
        }

        if (!select || !window.jQuery || !window.jQuery.fn || typeof window.jQuery.fn.selectpicker !== 'function') {
            return;
        }

        var picker = window.jQuery(select);

        if (picker.data('selectpicker')) {
            picker.selectpicker('refresh');
        }
    }

    function initializeMembershipPickers(root) {
        if (root && window.Selectpicker && typeof window.Selectpicker.getOrCreateInstance === 'function') {
            root.querySelectorAll('[data-contact-center-picker]').forEach(function (select) {
                window.Selectpicker.getOrCreateInstance(select);
            });

            return;
        }

        if (!root || !window.jQuery || !window.jQuery.fn || typeof window.jQuery.fn.selectpicker !== 'function') {
            return;
        }

        root.querySelectorAll('[data-contact-center-picker]').forEach(function (select) {
            var picker = window.jQuery(select);

            if (!picker.data('selectpicker')) {
                picker.selectpicker();
            }
        });
    }

    function setBusy(root, busy) {
        Array.prototype.forEach.call(root.querySelectorAll('button, select'), function (element) {
            element.disabled = busy;

            if (element.matches('select[data-contact-center-picker]')) {
                refreshMembershipPicker(element);
            }
        });
    }

    function setPresenceBusy(busy) {
        Array.prototype.forEach.call(document.querySelectorAll('[data-contact-center-presence-form] button'), function (button) {
            button.disabled = busy;
        });
    }

    function updatePresenceUi(snapshot) {
        if (!snapshot) {
            return;
        }

        // Known before anything else here: the phone needs its own user to answer the leg of a dial it is held for, on a
        // page without the presence header too.
        if (snapshot.userId) {
            ownUserId = snapshot.userId;
        }

        var container = document.querySelector('[data-contact-center-presence]');

        if (!container) {
            return;
        }

        var current = {
            status: snapshot.presenceStatus || 'Offline',
            reason: snapshot.presenceReason,
            requestedStatus: snapshot.requestedPresenceStatus
        };
        var labels = readPresenceLabels(container);
        var text = container.querySelector('[data-contact-center-presence-text]');
        var pending = container.querySelector('[data-contact-center-pending-presence]');
        var pendingText = pendingPresenceLabel ? pendingPresenceLabel(current, labels) : '';

        if (text) {
            text.textContent = presenceLabel ? presenceLabel(current, labels) : current.status;
        }

        // The break choice starts a break now, or only requests one while the agent's work holds them.
        if (breakChoiceLabel) {
            var breakChoice = breakChoiceLabel(current, labels);

            Array.prototype.forEach.call(container.querySelectorAll('[data-contact-center-break-choice]'), function (element) {
                element.textContent = breakChoice;
            });
        }

        if (pendingText) {
            if (!pending) {
                pending = document.createElement('span');
                pending.className = 'badge text-bg-warning';
                pending.setAttribute('data-contact-center-pending-presence', '');
                container.querySelector('[data-contact-center-presence-toggle]').appendChild(pending);
            }

            pending.textContent = pendingText;
        } else if (pending) {
            pending.remove();
        }
    }

    // The localized state labels the header renders with, read once from its data-presence-labels attribute.
    function readPresenceLabels(container) {
        if (!container.__contactCenterPresenceLabels) {
            try {
                container.__contactCenterPresenceLabels = JSON.parse(container.getAttribute('data-presence-labels') || '{}') || {};
            } catch (error) {
                container.__contactCenterPresenceLabels = {};
            }
        }

        return container.__contactCenterPresenceLabels;
    }

    function showMembershipError(root, api, message) {
        var error = root && root.querySelector('[data-contact-center-membership-error]');

        if (error) {
            error.textContent = message || '';
            error.hidden = !message;
        }

        if (message && api && typeof api.showError === 'function') {
            api.showError(message);
        }
    }

    function getOptionText(select, value) {
        if (!select) {
            return value;
        }

        var option = Array.prototype.find.call(select.options, function (candidate) {
            return candidate.value === String(value);
        });

        return option ? option.text : value;
    }

    function renderMembershipList(root, snapshot, queueSelect, campaignSelect) {
        var list = root.querySelector('[data-contact-center-membership-list]');

        if (!list) {
            return;
        }

        var queueText = root.getAttribute('data-contact-center-queue-text') || 'Queue';
        var campaignText = root.getAttribute('data-contact-center-campaign-text') || 'Campaign';
        var signOutText = root.getAttribute('data-contact-center-sign-out-item-text') || 'Sign out';
        var memberships = [];

        (snapshot.queueIds || []).forEach(function (queueId) {
            // Never surface a campaign's virtual routing queue; the agent manages the campaign instead.
            if (isCampaignQueue(queueId)) {
                return;
            }

            memberships.push({
                kind: 'queue',
                id: queueId,
                type: queueText,
                name: getOptionText(queueSelect, queueId)
            });
        });

        (snapshot.campaignIds || []).forEach(function (campaignId) {
            memberships.push({
                kind: 'campaign',
                id: campaignId,
                type: campaignText,
                name: getOptionText(campaignSelect, campaignId)
            });
        });

        list.replaceChildren();

        memberships.forEach(function (membership) {
            var item = document.createElement('div');
            item.className = 'list-group-item px-0 py-2 d-flex align-items-center justify-content-between gap-2';

            var label = document.createElement('span');
            label.className = 'small text-truncate';

            var typeLabel = document.createElement('span');
            typeLabel.className = 'text-body-secondary';
            typeLabel.textContent = membership.type + ':';

            label.appendChild(typeLabel);
            label.appendChild(document.createTextNode(' ' + membership.name));

            var button = document.createElement('button');
            button.type = 'button';
            button.className = 'btn btn-sm btn-outline-secondary flex-shrink-0 text-nowrap';
            button.setAttribute('data-contact-center-membership-sign-out', '');
            button.setAttribute('data-membership-kind', membership.kind);
            button.setAttribute('data-membership-id', membership.id);
            button.textContent = signOutText;

            item.appendChild(label);
            item.appendChild(button);
            list.appendChild(item);
        });
    }

    // Stands the soft phone by for an over-dialing campaign while the agent is Available and signed in to a campaign: a
    // leg the platform rings for a call this agent was claimed for is then answered at once, even when it arrives before
    // the push about the claim (see the telephony soft phone's soft-phone/predictive-standby.js).
    function syncPredictiveStandby(root, presenceStatus) {
        var api = root && root.__contactCenterSoftPhoneApi;
        if (!api || typeof api.setPredictiveStandby !== 'function') {
            return;
        }

        var snapshot = root.__contactCenterMembershipSnapshot || {};

        if (presenceStatus !== undefined && presenceStatus !== null && presenceStatus !== '') {
            root.__contactCenterPresenceStatus = normalizePresenceStatus
                ? normalizePresenceStatus(presenceStatus)
                : presenceStatus;
        }

        api.setPredictiveStandby(
            isStandbyEligible(root.__contactCenterPresenceStatus, snapshot.campaignIds || []),
            ownUserId || snapshot.userId || '');
    }

    // The agent is held Reserved for an automated dial (Power, Progressive, Predictive) accepted under this reservation
    // until the customer answers. The phone answers that call's leg by itself, as a dialer connects a live answer to the
    // agent; told only by the accept's own push, a phone that missed it rang the leg with Answer/Decline. Only this
    // agent's own hold is noted: a supervisor's connection also hears every other agent's presence.
    function noteDialHold(root, source) {
        var api = root && root.__contactCenterSoftPhoneApi;
        var reservationId = ownDialHoldReservationId ? ownDialHoldReservationId(source, ownUserId) : '';

        if (reservationId && api && typeof api.noteAcceptedDialHold === 'function') {
            api.noteAcceptedDialHold(reservationId, ownUserId);
        }
    }

    function updateMembershipUi(root, snapshot) {
        if (!root || !snapshot) {
            return;
        }

        root.__contactCenterMembershipSnapshot = snapshot;
        updatePresenceUi(snapshot);
        syncPredictiveStandby(root, snapshot.presenceStatus || 'Offline');
        noteDialHold(root, snapshot);

        var isSignedIn = !!(snapshot.queueIds && snapshot.queueIds.length) || !!(snapshot.campaignIds && snapshot.campaignIds.length);
        var signedInText = root.getAttribute('data-contact-center-signed-in-text') || 'Signed in';
        var offlineText = root.getAttribute('data-contact-center-offline-text') || 'Signed out';
        var badge = root.querySelector('[data-contact-center-membership-badge]');
        var signInPanel = root.querySelector('[data-contact-center-sign-in-panel]');
        var signOutPanel = root.querySelector('[data-contact-center-sign-out-panel]');
        var queueSelect = root.querySelector('select[name="selectedQueueIds"]');
        var campaignSelect = root.querySelector('select[name="selectedCampaignIds"]');

        if (badge) {
            badge.classList.toggle('text-bg-success', isSignedIn);
            badge.classList.toggle('text-bg-secondary', !isSignedIn);
            badge.textContent = isSignedIn ? signedInText : offlineText;
        }

        if (signInPanel) {
            signInPanel.hidden = isSignedIn;
        }

        if (signOutPanel) {
            signOutPanel.hidden = !isSignedIn;
        }

        applySelectedValues(queueSelect, snapshot.queueIds || []);
        applySelectedValues(campaignSelect, snapshot.campaignIds || []);
        renderMembershipList(root, snapshot, queueSelect, campaignSelect);
        showMembershipError(root, null, null);
    }

    /// Closes the dropdown the given control sits in, if it sits in one.
    function closeContainingDropdown(element) {
        if (!element || typeof element.closest !== 'function') {
            return;
        }

        var menu = element.closest('.dropdown-menu');

        if (!menu) {
            return;
        }

        var toggle = menu.parentElement
            ? menu.parentElement.querySelector('[data-bs-toggle="dropdown"]')
            : null;

        // Prefer Bootstrap's own API so its state stays consistent; fall back to the classes it toggles when it
        // is not on the page (this project has no jQuery, so there is no third option).
        if (toggle && window.bootstrap && window.bootstrap.Dropdown) {
            try {
                window.bootstrap.Dropdown.getOrCreateInstance(toggle).hide();

                return;
            } catch (error) { /* fall through to the class fallback */ }
        }

        menu.classList.remove('show');

        if (toggle) {
            toggle.classList.remove('show');
            toggle.setAttribute('aria-expanded', 'false');
        }
    }

    function bindPresenceForms(root, api, client) {
        if (!client || document.__contactCenterPresenceBound) {
            return;
        }

        document.__contactCenterPresenceBound = true;

        Array.prototype.forEach.call(document.querySelectorAll('[data-contact-center-presence-form]'), function (form) {
            form.addEventListener('submit', function (event) {
                var formData = new FormData(form);
                var status = event.submitter && event.submitter.getAttribute('data-presence-value');
                var reason = formData.get('presenceReason');

                if (!client.connection || client.connection.state !== 'Connected') {
                    return;
                }

                event.preventDefault();
                // Preventing the submit also prevents the navigation that would otherwise have dismissed the
                // menu, so it has to be closed here or it stays open over the state the agent just chose.
                closeContainingDropdown(event.submitter);
                setPresenceBusy(true);

                invokeHub(client, 'SetPresence', Number(status), reason)
                    .then(function (snapshot) {
                        updatePresenceUi(snapshot);
                        updateMembershipUi(root, snapshot);

                        if (snapshot && snapshot.presenceStatus === 'Available') {
                            return recoverSoftPhoneState(root, api, client);
                        }

                        return null;
                    })
                    .catch(function () {
                        var statusInput = form.querySelector('input[name="status"]');

                        if (!statusInput) {
                            statusInput = document.createElement('input');
                            statusInput.type = 'hidden';
                            statusInput.name = 'status';
                            form.appendChild(statusInput);
                        }

                        statusInput.value = status;
                        HTMLFormElement.prototype.submit.call(form);
                    })
                    .finally(function () {
                        setPresenceBusy(false);
                    });
            });
        });
    }

    function invokeHub(client, method) {
        if (!client || !client.connection || !client.started) {
            return Promise.resolve(null);
        }

        var args = Array.prototype.slice.call(arguments, 2);

        return client.started.then(function () {
            return client.connection.invoke.apply(client.connection, [method].concat(args));
        });
    }

    function postQueuedVoiceSync(root, api, client) {
        if (!root || !api || !client) {
            return Promise.resolve();
        }

        var connection = api.getConnection && api.getConnection();

        if (!connection || connection.state !== 'Connected') {
            return Promise.resolve();
        }

        if (api.__contactCenterQueuedVoiceSyncPromise) {
            return api.__contactCenterQueuedVoiceSyncPromise;
        }

        api.__contactCenterQueuedVoiceSyncPromise = invokeHub(client, 'SyncQueuedVoiceWork')
            .catch(function () { })
            .finally(function () {
                api.__contactCenterQueuedVoiceSyncPromise = null;
            });

        return api.__contactCenterQueuedVoiceSyncPromise;
    }

    function restorePendingIncomingOffer(root, api, client, attemptsRemaining) {
        if (!root || !api || !client || typeof api.setIncomingOffer !== 'function') {
            return Promise.resolve(null);
        }

        attemptsRemaining = typeof attemptsRemaining === 'number' ? attemptsRemaining : 3;

        var connection = api.getConnection && api.getConnection();
        var currentCall = api.getCurrentCall && api.getCurrentCall();

        if (!connection || connection.state !== 'Connected' || isBlockingActiveCall(currentCall)) {
            return Promise.resolve(null);
        }

        if (api.__contactCenterPendingOfferPromise) {
            return api.__contactCenterPendingOfferPromise;
        }

        api.__contactCenterPendingOfferPromise = invokeHub(client, 'GetCurrentIncomingOffer')
            .then(function (offer) {
                if (offer && offer.call && !isBlockingActiveCall(api.getCurrentCall && api.getCurrentCall())) {
                    api.setIncomingOffer(offer.call, offer.context || null);
                }

                return offer;
            })
            .catch(function () {
                if (attemptsRemaining > 0) {
                    return new Promise(function (resolve) {
                        window.setTimeout(resolve, 250);
                    }).then(function () {
                        api.__contactCenterPendingOfferPromise = null;

                        return restorePendingIncomingOffer(root, api, client, attemptsRemaining - 1);
                    });
                }

                return null;
            })
            .finally(function () {
                api.__contactCenterPendingOfferPromise = null;
            });

        return api.__contactCenterPendingOfferPromise;
    }

    function recoverSoftPhoneState(root, api, client) {
        return restorePendingIncomingOffer(root, api, client)
            .then(function (offer) {
                return offer ? null : postQueuedVoiceSync(root, api, client);
            });
    }

    function bindMembershipForms(root, api, client) {
        if (!root || root.__contactCenterMembershipBound) {
            return;
        }

        root.__contactCenterMembershipBound = true;

        var signInForm = root.querySelector('[data-contact-center-sign-in-form]');
        var signOutForm = root.querySelector('[data-contact-center-sign-out-form]');
        var queueSelect = root.querySelector('select[name="selectedQueueIds"]');
        var campaignSelect = root.querySelector('select[name="selectedCampaignIds"]');

        initializeMembershipPickers(root);

        if (signInForm) {
            signInForm.addEventListener('submit', function (event) {
                var queueIds = getSelectedValues(queueSelect);
                var campaignIds = getSelectedValues(campaignSelect);

                if (!queueIds.length && !campaignIds.length) {
                    event.preventDefault();
                    showMembershipError(
                        root,
                        api,
                        root.getAttribute('data-contact-center-selection-required') || 'Select at least one queue or campaign before signing in.');

                    return;
                }

                if (!client) {
                    return;
                }

                event.preventDefault();
                setBusy(root, true);
                showMembershipError(root, null, null);

                invokeHub(client, 'SignIn', queueIds, campaignIds)
                    .then(function (snapshot) {
                        updateMembershipUi(root, snapshot);

                        return recoverSoftPhoneState(root, api, client);
                    })
                    .catch(function (error) {
                        showMembershipError(root, api, error && error.message ? error.message : String(error));
                    })
                    .finally(function () {
                        setBusy(root, false);
                    });
            });
        }

        if (signOutForm) {
            signOutForm.addEventListener('submit', function (event) {
                if (!client) {
                    return;
                }

                event.preventDefault();
                setBusy(root, true);
                showMembershipError(root, null, null);

                invokeHub(client, 'SignOut')
                    .then(function (snapshot) {
                        updateMembershipUi(root, snapshot);

                        if (api && typeof api.clearIncomingOffer === 'function') {
                            api.clearIncomingOffer();
                        }
                    })
                    .catch(function (error) {
                        showMembershipError(root, api, error && error.message ? error.message : String(error));
                    })
                    .finally(function () {
                        setBusy(root, false);
                    });
            });
        }

        root.addEventListener('click', function (event) {
            var button = event.target.closest('[data-contact-center-membership-sign-out]');

            if (!button || !client) {
                return;
            }

            event.preventDefault();

            var snapshot = root.__contactCenterMembershipSnapshot || {
                queueIds: getSelectedValues(queueSelect),
                campaignIds: getSelectedValues(campaignSelect)
            };
            var kind = button.getAttribute('data-membership-kind');
            var membershipId = button.getAttribute('data-membership-id');

            // Send only real queues and the remaining campaigns; the server re-derives each campaign's virtual
            // queue from the campaign list, so dropping a campaign here also drops its queue automatically.
            var queueIds = (snapshot.queueIds || []).filter(function (queueId) {
                return !isCampaignQueue(queueId) && (kind !== 'queue' || queueId !== membershipId);
            });
            var campaignIds = (snapshot.campaignIds || []).filter(function (campaignId) {
                return kind !== 'campaign' || campaignId !== membershipId;
            });
            var method = queueIds.length || campaignIds.length ? 'UpdateMemberships' : 'SignOut';
            var args = method === 'UpdateMemberships' ? [queueIds, campaignIds] : [];

            setBusy(root, true);
            showMembershipError(root, null, null);

            invokeHub.apply(null, [client, method].concat(args))
                .then(function (updatedSnapshot) {
                    updateMembershipUi(root, updatedSnapshot);

                    if (method === 'SignOut' && api && typeof api.clearIncomingOffer === 'function') {
                        api.clearIncomingOffer();
                    }
                })
                .catch(function (error) {
                    showMembershipError(root, api, error && error.message ? error.message : String(error));
                })
                .finally(function () {
                    setBusy(root, false);
                });
        });
    }

    function showSupervisorMessage(root, notification) {
        if (!notification || typeof supervisorMessageHtml !== 'function') {
            return;
        }

        var html = supervisorMessageHtml(notification, {
            messageFrom: root.getAttribute('data-contact-center-message-from'),
            messageFromSupervisor: root.getAttribute('data-contact-center-message-from-supervisor'),
            dismiss: root.getAttribute('data-contact-center-message-dismiss')
        });

        if (!html) {
            return;
        }

        var phone = root.closest('.telephony-soft-phone') || document.body;
        var list = phone.querySelector('[data-cc-supervisor-messages]');

        if (!list) {
            list = document.createElement('div');
            list.setAttribute('data-cc-supervisor-messages', '');
            list.addEventListener('click', function (event) {
                var dismiss = event.target.closest('[data-cc-dismiss-message]');

                if (dismiss) {
                    var message = dismiss.closest('[data-cc-supervisor-message]');

                    if (message) {
                        message.remove();
                    }
                }
            });

            var anchor = phone.querySelector('[data-telephony-active-calls]') || phone.querySelector('[data-telephony-error]');

            if (anchor && anchor.parentNode) {
                anchor.parentNode.insertBefore(list, anchor);
            } else {
                phone.appendChild(list);
            }
        }

        list.insertAdjacentHTML('afterbegin', html);
    }

    function wireSoftPhone(root, api) {
        if (!root || !api || api.__contactCenterQueuedVoiceSyncBound) {
            return;
        }

        var hubUrl = root.getAttribute('data-contact-center-hub-url');
        var client = window.contactCenterRealTime && hubUrl
            ? window.contactCenterRealTime.connect({
                hubUrl: hubUrl,
                onSnapshot: function (snapshot) {
                    updateMembershipUi(root, snapshot);
                },
                onReconnected: function () {
                    recoverSoftPhoneState(root, api, client);
                },
                // Nothing reaches the agent any more, whatever the last snapshot said.
                onSessionEnded: function () {
                    updatePresenceUi({ presenceStatus: 'Offline' });
                    syncPredictiveStandby(root, 'Offline');
                }
            })
            : null;

        api.__contactCenterQueuedVoiceSyncBound = true;
        root.__contactCenterSoftPhoneApi = api;
        syncPredictiveStandby(root);

        // A snapshot that arrived before the phone's API was attached still names the dial the agent is held for.
        noteDialHold(root, root.__contactCenterMembershipSnapshot);

        bindMembershipForms(root, api, client);
        bindPresenceForms(root, api, client);

        if (client && client.connection) {
            // Reflect server-driven presence changes (e.g. entering wrap-up after a call, or returning to
            // Available after the activity is dispositioned) on the soft phone in real time, not just when the
            // agent changes their own status.
            client.connection.on('PresenceChanged', function (notification) {
                if (!notification || (isOwnPresence && !isOwnPresence(notification, ownUserId))) {
                    return;
                }

                updatePresenceUi({
                    presenceStatus: notification.status,
                    presenceReason: notification.reason,
                    requestedPresenceStatus: notification.requestedStatus
                });

                syncPredictiveStandby(root, notification.status);
                noteDialHold(root, notification);
            });

            client.connection.on('OfferReceived', function () {
                // The soft phone never navigates on an offer. It runs chromeless in its own window (the /softphone
                // page and the browser extension), so screen-popping the assigned record here would redirect the
                // phone away from the live call. Record pop-on-offer is owned exclusively by the docked agent bar,
                // which lives in the CRM admin chrome; the phone only refreshes its own in-place offer state.
                recoverSoftPhoneState(root, api, client);
            });

            client.connection.on('OfferRevoked', function (notification) {
                // Another agent's offer, sent here for the queue's or a supervisor's view: nothing on this phone is about
                // it. Acting on it armed this phone to answer the accepted offer's leg, and the next call to reach it --
                // that agent calling this one's extension -- was answered by itself.
                if (isOwnOfferNotification && !isOwnOfferNotification(notification, ownUserId)) {
                    return;
                }

                // A copy of this offer still on its way here (an offer lookup in flight) must not reopen it.
                if (notification && notification.reservationId && typeof api.markOfferSettled === 'function') {
                    api.markOfferSettled({ reservationId: notification.reservationId });
                }

                if (typeof api.clearIncomingOffer === 'function') {
                    var reason = notification && notification.reason;
                    var accepted = reason === 2 || reason === 'Accepted';
                    var acceptPending = typeof api.isIncomingAcceptPending === 'function' && api.isIncomingAcceptPending();

                    // The platform may have rung this browser with the offer's leg while the offer was ringing. Accepted
                    // (wherever the accept was made), this page answers that leg if it is the one holding it; otherwise
                    // the leg is hung up.
                    var answeredHeldLeg = typeof api.settleOfferLeg === 'function' &&
                        api.settleOfferLeg(notification && notification.reservationId, accepted);

                    // An accepted offer means the platform is about to deliver the routed leg to this browser.
                    // The accept can be made from the docked agent bar in the CRM chrome rather than from the
                    // phone, and in that case nothing here is pending, so the phone would treat the arriving leg
                    // as an unsolicited incoming call and tear it down -- the provider reports that as a busy
                    // refusal and the agent is never connected. Arming covers the accept wherever it was made;
                    // the arm is one-shot and for this offer alone, so an accept made in the phone (already covered
                    // by its own pending state) is unaffected and a later call is never answered on its strength.
                    if (accepted && !answeredHeldLeg && typeof api.armInboundAutoAnswer === 'function') {
                        api.armInboundAutoAnswer(notification.reservationId, notification.userId, ownUserId);
                    }

                    api.clearIncomingOffer({
                        preserveCurrentCall: accepted && acceptPending,
                        preservePendingAccept: accepted && acceptPending
                    });
                }
            });

            // A supervisor's message: shown where the phone shows its calls, whatever tab is open, until dismissed.
            client.connection.on('SupervisorMessage', function (notification) {
                showSupervisorMessage(root, notification);
            });
        }

        api.started.then(function () {
            if (!client) {
                return null;
            }

            return client.started;
        }).then(function () {
            return recoverSoftPhoneState(root, api, client);
        }).then(function () {
            var connection = api.getConnection && api.getConnection();

            if (connection && typeof connection.onreconnected === 'function') {
                connection.onreconnected(function () {
                    return recoverSoftPhoneState(root, api, client);
                });
            }
        }).catch(function () { });
    }

    function connectSoftPhone(root, attemptsRemaining) {
        var api = window.telephonySoftPhone &&
            window.telephonySoftPhone.getInstance &&
            window.telephonySoftPhone.getInstance();

        if (api) {
            wireSoftPhone(root, api);

            return;
        }

        if (attemptsRemaining <= 0) {
            return;
        }

        window.setTimeout(function () {
            connectSoftPhone(root, attemptsRemaining - 1);
        }, 100);
    }

    function initialize() {
        document.querySelectorAll('[data-contact-center-hub-url]').forEach(function (root) {
            connectSoftPhone(root, 30);
        });
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initialize, { once: true });
    } else {
        initialize();
    }
})(window, document);
