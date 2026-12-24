// @ts-check
/*
 * The decisions the messaging workspace page makes about what it hears, kept free of the DOM so they can be tested.
 *
 * The page shows a customer list and one customer's conversation, with a tab per channel above it. A new message can
 * belong to the conversation on screen (append it), to another channel of the customer on screen (badge that
 * channel's tab), or to somebody else (reorder the list and raise a toast). Getting that wrong either hides a waiting
 * customer or badges the thread the agent is already reading.
 *
 * An ES module: the scripts that use it import it, and the asset build bundles it into each of them; the unit tests
 * import it directly.
 */

// .NET ticks are ~18-digit values beyond JavaScript's safe-integer range, so they are compared as BigInt and
// returned as the exact decimal string. Rounding them (parseInt) made the server re-send the newest message on
// every poll, which piled up as duplicates.
export function maxTicks(values) {
    var max = 0n;

    (values || []).forEach(function (raw) {
        if (!raw) {
            return;
        }

        try {
            var ticks = BigInt(raw);

            if (ticks > max) {
                max = ticks;
            }
        } catch (e) {
            // A malformed value is ignored rather than breaking the poll.
        }
    });

    return max.toString();
}

// Classifies an inbound-message notification against what is on screen.
//   'thread'   - it belongs to the open conversation: append it.
//   'tab'      - it belongs to the open customer on another channel: badge that channel's tab.
//   'elsewhere'- it belongs to another customer (or nothing is open).
export function classifyInbound(notification, view) {
    if (!notification) {
        return 'elsewhere';
    }

    var openConversationId = view && view.conversationId;
    var openCustomerKey = view && view.customerKey;

    if (openConversationId && notification.conversationId === openConversationId) {
        return 'thread';
    }

    if (openCustomerKey && notification.customerKey === openCustomerKey && notification.channel) {
        return 'tab';
    }

    return 'elsewhere';
}

// The badge a channel tab shows after a notification for that channel. The notification carries the unread count
// of the conversation it belongs to, which is authoritative for that conversation, so the badge never drifts from
// what the server holds the way incrementing on every event did.
export function tabBadgeCount(notification) {
    var count = notification && Number(notification.unreadCount);

    return count > 0 ? Math.floor(count) : 1;
}

// Whether a list row survives the search box. Every term must appear, in any order and case.
export function rowMatchesFilter(filterValue, term) {
    var terms = (term || '').toLowerCase().split(/\s+/).filter(function (part) { return part.length > 0; });

    if (terms.length === 0) {
        return true;
    }

    var value = (filterValue || '').toLowerCase();

    return terms.every(function (part) { return value.indexOf(part) >= 0; });
}

// Whether the server already narrowed the list to the search box's term, so every row it sent is a match: a customer
// found by their address digits or by a contact name the row does not spell out must not be hidden again here.
export function isSearchAppliedByServer(term, appliedTerm) {
    var typed = (term || '').trim().toLowerCase();

    return typed.length > 0 && typed === (appliedTerm || '').trim().toLowerCase();
}

// The address the customer list is re-read from: the page's own list address with the search box's term. A new term
// starts again from the first page of matches; the term the page was opened with keeps the page it was opened on.
export function inboxListUrl(inboxUrl, baseUrl, term, loadedTerm) {
    var url = new URL(String(inboxUrl), String(baseUrl));
    var typed = (term || '').trim();

    if (typed) {
        url.searchParams.set('q', typed);
    } else {
        url.searchParams.delete('q');
    }

    if (typed !== (loadedTerm || '').trim()) {
        url.searchParams.set('page', '1');
    }

    return url.pathname + url.search;
}

// Picks the incoming bubbles that are not on screen yet. A bubble is recognised by its message id, or by its
// creation ticks when it has none, and the batch itself cannot add the same bubble twice.
export function selectNewBubbles(existing, incoming) {
    var seenIds = {};
    var seenTicks = {};

    (existing || []).forEach(function (bubble) {
        if (bubble.id) { seenIds[bubble.id] = true; }
        if (bubble.ticks) { seenTicks[bubble.ticks] = true; }
    });

    return (incoming || []).filter(function (bubble) {
        if ((bubble.id && seenIds[bubble.id]) || (!bubble.id && bubble.ticks && seenTicks[bubble.ticks])) {
            return false;
        }

        if (bubble.id) { seenIds[bubble.id] = true; }
        if (bubble.ticks) { seenTicks[bubble.ticks] = true; }

        return true;
    });
}

// How many of the newly appended bubbles the agent has not seen yet. A customer's message that lands while the agent
// is scrolled up reading history, or has switched to another browser tab, is waiting for them even though it is in
// the open thread, so the open channel's tab counts it until they come back to the bottom.
export function unseenInboundCount(bubbles, seen) {
    if (seen) {
        return 0;
    }

    return (bubbles || []).filter(function (bubble) { return bubble && bubble.inbound; }).length;
}

// Whether the open thread is in front of the agent: the page is showing and they are at the bottom of the thread,
// where a new message lands. Only then does reading the thread mark it read; otherwise the new messages wait,
// counted on the menu, until the agent comes back to them.
export function isThreadInView(pageHidden, pinnedToBottom) {
    return !pageHidden && !!pinnedToBottom;
}

// A link built from page data only ever leads back into this site over http(s), returned as a path, so a crafted
// value such as a javascript: URL or another site's address can never become a clickable link.
export function sameOriginUrl(value, baseUrl) {
    if (!value) {
        return null;
    }

    try {
        var base = new URL(String(baseUrl));
        var url = new URL(String(value), base);

        if ((url.protocol === 'http:' || url.protocol === 'https:') && url.origin === base.origin) {
            return url.pathname + url.search + url.hash;
        }
    } catch (e) {
        // A value that is not a URL is simply not linked.
    }

    return null;
}

// Classifies a notification that a conversation changed hands against who is looking. A transfer reaches the
// recipient, the queue whose pool it went to and whoever held it before, and each is told something different.
//   'to-me'          - it was transferred to the viewing agent: say who sent it.
//   'assigned-to-me' - routing or another person assigned it to the viewing agent: say who it is with.
//   'away'           - the conversation on screen was moved on by somebody else: say where it went.
//   'to-queue'       - it was sent back to a queue's shared pool the viewer serves: say so.
//   'refresh'        - the viewer's own claim, reply or transfer, or a change that is not theirs to hear about:
//                      only the list needs to catch up.
export function classifyAssignment(notification, view) {
    if (!notification) {
        return 'refresh';
    }

    var agentId = view && view.agentId;
    var assignedBy = notification.assignedByAgentId || notification.transferredByAgentId;

    // Whoever made the assignment already knows: a claim, their own reply, or their transfer only refreshes their list.
    if (agentId && assignedBy === agentId) {
        return 'refresh';
    }

    if (!notification.isTransfer) {
        // Routing or someone else put a conversation in this agent's inbox that was not already there.
        return agentId && notification.assignedAgentId === agentId && notification.previousAgentId !== agentId
            ? 'assigned-to-me'
            : 'refresh';
    }

    if (agentId && notification.assignedAgentId === agentId) {
        return 'to-me';
    }

    if (view && view.conversationId && notification.conversationId === view.conversationId) {
        return 'away';
    }

    if (!notification.assignedAgentId && notification.ownerQueueId) {
        return 'to-queue';
    }

    return 'refresh';
}

// Fills the numbered placeholders ({0}, {1}, ...) of a localized text the page carries for script to complete.
export function formatText(template, values) {
    var args = values || [];

    return String(template || '').replace(/\{(\d+)\}/g, function (match, index) {
        var value = args[Number(index)];

        return value === undefined || value === null ? '' : String(value);
    });
}

// The title of the toast a transfer raises, by what classifyAssignment made of it. The names were captured when the
// transfer happened, and one that is missing reads as "Someone" rather than leaving a gap in the sentence.
//   texts - the page's localized sentences: someone, toYou, assigned, assignedFrom, toQueue, toYourQueue and away.
// Returns null for a kind that raises no toast.
export function assignmentToastTitle(kind, notification, texts) {
    var text = texts || {};
    var by = (notification && notification.transferredByName) || text.someone;

    switch (kind) {
        case 'to-me':
            return formatText(text.toYou, [by]);

        case 'assigned-to-me':
            return notification && notification.contactAddress
                ? formatText(text.assignedFrom, [notification.contactAddress])
                : text.assigned || null;

        case 'to-queue':
            return notification && notification.transferredToName
                ? formatText(text.toQueue, [by, notification.transferredToName])
                : formatText(text.toYourQueue, [by]);

        case 'away':
            return formatText(text.away, [(notification && notification.transferredToName) || text.someone]);

        default:
            return null;
    }
}

// The body of the toast an assignment raises: who the conversation is with and its latest message, so the agent knows
// what landed in their inbox before opening it. A routed assignment already names the contact in its title.
export function assignmentToastBody(kind, notification) {
    if (!notification) {
        return '';
    }

    var preview = notification.preview || '';

    if (kind === 'assigned-to-me' || !notification.contactAddress) {
        return preview;
    }

    return preview ? notification.contactAddress + ': ' + preview : notification.contactAddress;
}

// The transfer form carries a picker for a person and one for a queue; only the chosen one must hold a selection.
export function transferTargetInputName(targetType) {
    return targetType === 'Queue' ? 'targetQueueId' : 'targetAgentId';
}

// Remembers, for a short window, which notifications were already announced. A transfer is sent to the
// recipient's own group and to the group of the queue the conversation belongs to, and a recipient who serves
// that queue is in both, so the same event arrives twice on one connection and was announced twice.
//   isNew(key) - true the first time a key is offered within the window, false for a repeat of it.
export function createRecentNotifications(windowMs, now) {
    var seen = {};
    var clock = now || function () { return Date.now(); };

    return {
        isNew: function (key) {
            var at = clock();

            Object.keys(seen).forEach(function (existing) {
                if (at - seen[existing] >= windowMs) {
                    delete seen[existing];
                }
            });

            if (Object.prototype.hasOwnProperty.call(seen, key)) {
                return false;
            }

            seen[key] = at;

            return true;
        },
    };
}

// What a notification is recognised by when repeats are folded: what happened, and to which conversation.
export function notificationKey(kind, notification) {
    return String(kind) + ':' + ((notification && notification.conversationId) || '');
}

// Whether the page is on its way to another page. Something else on the page (the contact center bar opening a call's
// record, a menu link) can send the browser elsewhere while the agent is still typing. The old page stays on screen
// and keeps taking keys until the next one arrives, so an Enter pressed in that time posted the half-written reply
// and, being the later navigation, cancelled the page that was opening. The composer sends nothing while this says the
// page is leaving. The browser gives no sign when the agent chooses to stay on the page, so the guard lifts by itself
// after `windowMs`.
//   arm()       - the page started to leave (beforeunload).
//   reset()     - the page is back in use (restored from the back-forward cache).
//   isLeaving() - true from arm() until reset() or until windowMs has passed.
export function createLeaveGuard(windowMs, now) {
    var clock = now || function () { return Date.now(); };
    var armedAt = null;

    return {
        arm: function () {
            armedAt = clock();
        },
        reset: function () {
            armedAt = null;
        },
        isLeaving: function () {
            if (armedAt === null) {
                return false;
            }

            if (clock() - armedAt >= windowMs) {
                armedAt = null;

                return false;
            }

            return true;
        },
    };
}

// Where the browser tab keeps an unsent reply to one conversation. The key names the conversation, so a draft only
// ever comes back into the composer of the conversation it was written for, never into another customer's.
export function composerDraftKey(conversationId) {
    return conversationId ? 'crestapps-messaging-draft:' + conversationId : null;
}
