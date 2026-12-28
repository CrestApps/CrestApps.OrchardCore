/*
 * Messaging notifications on every admin page but the workspace: a toast when a customer writes or a conversation is
 * handed to the user, and the count on the Messaging menu item. Before this only the workspace listened, so an agent
 * reading any other admin page heard nothing until they went back to the inbox.
 *
 * The page listens on the messaging hub passively. It never checks in, and the hub does not record a passive
 * connection as presence, so an agent who is only browsing other admin pages does not count as being at the
 * workspace, and routed distribution does not push conversations at somebody with no inbox on screen.
 */
import {
    assignmentToastBody,
    assignmentToastTitle,
    classifyAssignment,
    createRecentNotifications,
    formatText,
    notificationKey,
    sameOriginUrl,
} from './shared/messaging-state.js';
import { pageSession } from '../../../CrestApps.OrchardCore.Resources/Assets/js/session/page-session.js';
import { createAttentionBadge } from './shared/messaging-attention-badge.js';

(function (root) {
    'use strict';

    var host = document.querySelector('[data-messaging-notifications]');

    if (!host) {
        return;
    }

    // No conversation is on screen here, so a transfer is only news when it is to this agent or to a queue they serve.
    var view = {
        agentId: host.getAttribute('data-agent-id') || null,
        conversationId: null,
    };

    var hubUrl = host.getAttribute('data-hub-url');
    var conversationUrlTemplate = host.getAttribute('data-conversation-url');
    var newMessageText = host.getAttribute('data-new-message-text');
    var newMessageFromText = host.getAttribute('data-new-message-from-text');
    var openText = host.getAttribute('data-open-text');
    var closeText = host.getAttribute('data-close-text');
    var transferTexts = {
        someone: host.getAttribute('data-someone-text'),
        toYou: host.getAttribute('data-transferred-to-you-text'),
        assigned: host.getAttribute('data-assigned-to-you-text'),
        assignedFrom: host.getAttribute('data-assigned-from-to-you-text'),
        toQueue: host.getAttribute('data-transferred-to-queue-text'),
        toYourQueue: host.getAttribute('data-transferred-to-your-queue-text'),
    };

    // Long enough to read a line of preview. What a toast announced stays counted on the menu after it goes.
    var toastDelayMs = 8000;

    // A recipient can hear the same event through two of their groups; it is announced once.
    var recent = createRecentNotifications(5000);
    var badge = createAttentionBadge(host.getAttribute('data-attention-url'));

    function conversationHref(conversationId) {
        if (!conversationId || !conversationUrlTemplate) {
            return null;
        }

        return sameOriginUrl(
            conversationUrlTemplate.replace('__ID__', encodeURIComponent(conversationId)),
            root.location.href);
    }

    // ---- Toasts ------------------------------------------------------------------------------------------------

    function showToast(title, body, href) {
        var container = document.querySelector('[data-messaging-toast-container]');

        if (!container) {
            return;
        }

        var toast = document.createElement('div');
        toast.className = 'toast';
        toast.setAttribute('role', 'alert');
        toast.setAttribute('aria-live', 'assertive');
        toast.setAttribute('aria-atomic', 'true');

        var header = document.createElement('div');
        header.className = 'toast-header';

        var icon = document.createElement('i');
        icon.className = 'fa-solid fa-comments text-primary me-2';
        icon.setAttribute('aria-hidden', 'true');
        header.appendChild(icon);

        var strong = document.createElement('strong');
        strong.className = 'me-auto text-truncate';
        strong.textContent = title;
        header.appendChild(strong);

        var close = document.createElement('button');
        close.type = 'button';
        close.className = 'btn-close';
        close.setAttribute('data-bs-dismiss', 'toast');
        close.setAttribute('aria-label', closeText || '');
        header.appendChild(close);

        var bodyElement = document.createElement('div');
        bodyElement.className = 'toast-body';

        if (body) {
            var preview = document.createElement('div');
            preview.className = 'text-break';
            // textContent (not innerHTML) so message content can never inject markup.
            preview.textContent = body;
            bodyElement.appendChild(preview);
        }

        if (href) {
            // The link starts at this page's own origin and takes only its path, query and fragment from the page data,
            // so it can never lead to another site or run script, whatever the data holds.
            var target = new URL(href, root.location.origin);
            var link = document.createElement('a');
            link.href = root.location.origin;
            link.pathname = target.pathname;
            link.search = target.search;
            link.hash = target.hash;
            link.className = 'd-block fw-semibold' + (body ? ' mt-2' : '');
            link.textContent = openText;
            bodyElement.appendChild(link);

            // The whole toast opens the conversation, not only its link; the close button still only closes it. A
            // click elsewhere on the toast follows the link itself, so it goes where the link goes.
            toast.style.cursor = 'pointer';
            toast.addEventListener('click', function (event) {
                if (event.target.closest('.btn-close') || event.target.closest('a')) {
                    return;
                }

                link.click();
            });
        }

        toast.appendChild(header);
        toast.appendChild(bodyElement);
        container.appendChild(toast);

        if (root.bootstrap && root.bootstrap.Toast) {
            // Bootstrap holds the timer while the pointer or focus is on the toast, so it never vanishes mid-read.
            new root.bootstrap.Toast(toast, { autohide: true, delay: toastDelayMs }).show();
            toast.addEventListener('hidden.bs.toast', function () { toast.remove(); });
        } else {
            toast.classList.add('show');
            close.addEventListener('click', function () { toast.remove(); });
            setTimeout(function () { toast.remove(); }, toastDelayMs);
        }
    }

    // ---- Real time ---------------------------------------------------------------------------------------------

    function onInbound(notification) {
        badge.schedule();

        if (!notification || !recent.isNew(notificationKey('inbound', notification))) {
            return;
        }

        showToast(
            notification.contactAddress ? formatText(newMessageFromText, [notification.contactAddress]) : newMessageText,
            notification.preview || '',
            conversationHref(notification.conversationId));
    }

    function onAssigned(notification) {
        badge.schedule();

        var kind = classifyAssignment(notification, view);

        // The agent's own claim, reply or transfer, or somebody else's conversation, only changes the count.
        if ((kind !== 'to-me' && kind !== 'assigned-to-me' && kind !== 'to-queue') || !recent.isNew(notificationKey(kind, notification))) {
            return;
        }

        if (kind !== 'to-queue') {
            // Routing announces the thread it pushed to this agent just before its message; that message is not
            // announced a second time.
            recent.isNew(notificationKey('inbound', notification));
        }

        showToast(
            assignmentToastTitle(kind, notification, transferTexts),
            assignmentToastBody(kind, notification),
            conversationHref(notification.conversationId));
    }

    badge.start();

    if (!root.signalR || !hubUrl) {
        return;
    }

    // Tried again a few times when the first connect fails (a restart, a proxy hiccup); once connected, the client's
    // own automatic reconnect takes over. The menu count keeps refreshing on its own either way.
    var startAttempts = 0;
    var maxStartAttempts = 5;
    var startRetryMs = 15000;

    try {
        var connection = new root.signalR.HubConnectionBuilder()
            .withUrl(hubUrl + (hubUrl.indexOf('?') >= 0 ? '&' : '?') + 'passive=1')
            .withAutomaticReconnect()
            // Every admin page runs this, so only a real failure is worth a line in the console.
            .configureLogging(root.signalR.LogLevel ? root.signalR.LogLevel.Error : 4)
            .build();

        connection.on('NewInboundMessage', onInbound);
        connection.on('ConversationAssigned', onAssigned);

        // Delivery receipts and missed first responses are the workspace's to show. They are still received here, and
        // a named no-op keeps the client from warning about an event it has no handler for.
        connection.on('MessageDeliveryUpdated', function () { });
        connection.on('FirstResponseBreached', function () { });

        connection.onreconnected(function () {
            badge.refresh(true);
        });

        var start = function () {
            if (pageSession().isEnded()) { return; }

            startAttempts++;

            connection.start().catch(function () {
                pageSession().check();

                if (startAttempts < maxStartAttempts) {
                    setTimeout(start, startRetryMs);
                }
            });
        };

        pageSession().followConnection(connection, function () {
            startAttempts = 0;
            start();
        });

        start();
    } catch (e) {
        // SignalR unavailable; the menu count still refreshes on its own.
    }
}(typeof globalThis !== 'undefined' ? globalThis : window));
