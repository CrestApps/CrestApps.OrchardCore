// @ts-check
/*
 * Ties the page's AI chats to the person's session (see session/session-monitor.js). A chat sends its messages over a
 * live connection, which counts as nobody's activity and closes when the session ends. So what the person types and
 * clicks in a chat is reported as their activity, a message written after the session ended stays in the box, and the
 * chat connects again once the person signed in.
 *
 * The chats themselves come from the @crestapps/ai-chat-ui package. This reads the same configuration elements, and
 * looks a chat up when it needs it, since a chat may start after this script. For visitors there is no session.
 */
(() => {
    const session = /** @type {any} */ (window).crestAppsSession;

    if (!session) {
        return;
    }

    const activityEvents = ['input', 'change', 'keydown', 'pointerdown'];
    const kinds = [
        { attribute: 'data-coreai-chat-config', app: '__coreAIChatApp' },
        { attribute: 'data-coreai-chat-widget-config', app: '__coreAIChatWidgetApp' },
        { attribute: 'data-chat-interaction-config', app: '__chatInteractionApp', hasSettings: true },
    ];

    const readConfig = (element, attribute) => {
        try {
            const config = JSON.parse(element.getAttribute(attribute) || '{}');

            return config.chatConfig || config;
        } catch {
            return {};
        }
    };

    const find = (selector) => (selector ? document.querySelector(selector) : null);

    const follow = (element, kind) => {
        const config = readConfig(element, kind.attribute);
        const input = find(config.inputElementSelector);
        const button = find(config.sendButtonElementSelector);
        let hasUnsavedSettings = false;

        session.guardSend(input, button);

        // The settings beside a chat interaction are saved over its connection too, so the whole page is the chat's.
        (kind.hasSettings ? [document] : [input, button, find(config.chatContainerElementSelector)])
            .forEach((area) => session.trackActivity(area, activityEvents));

        if (kind.hasSettings) {
            document.addEventListener('change', (event) => {
                hasUnsavedSettings ||= event.isTrusted && event.target !== input && session.isEnded();
            }, true);
        }

        session.onEnded(() => {
            Promise.resolve(element[kind.app]?.connection?.stop()).catch(() => { /* already closed */ });
        });

        session.onResumed(async () => {
            const chat = element[kind.app];

            if (!chat?.connection || chat.hasEnded) {
                return;
            }

            try {
                // Waits for a stop that is still on its way.
                await chat.connection.stop();
                await chat.connection.start();

                if (hasUnsavedSettings) {
                    hasUnsavedSettings = false;
                    await chat.saveSettings?.();
                }

                // What was answered meanwhile, and the conversation's own updates, as after a dropped connection.
                chat.reloadCurrentInteraction?.();

                if (chat.isSessionStarted) {
                    chat.reloadCurrentSession?.();
                }
            } catch (error) {
                console.error('The chat could not connect again.', error);
                session.check();
            }
        });
    };

    kinds.forEach((kind) => document.querySelectorAll(`[${kind.attribute}]`).forEach((element) => follow(element, kind)));
})();
