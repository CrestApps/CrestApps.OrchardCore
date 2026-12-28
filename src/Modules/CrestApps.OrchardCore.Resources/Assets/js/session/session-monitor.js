// @ts-check
/*
 * Notices that the person's session ended while a page stays open. A page that asks the server for something on its own
 * gets a refusal then (401, 403, or a redirect to the sign-in page), and used to read it as "nothing new" and go on
 * showing old data. Here one refusal is checked with the server; when the session did end, the page stops asking, says
 * so, and goes on once the person signed in again.
 *
 * An ES module with no page of its own: session.js makes the one monitor of a page and shows the notice, and the unit
 * tests import this file directly.
 */

// How often a person's input is reported while they keep typing or clicking.
export const activityIntervalMs = 60000;

const checkTimeoutMs = 10000;

// Whether an answer may mean that the session ended. A refused antiforgery token (400) is one: it was made for the
// person who is no longer signed in.
export function isRefused(response) {
    return !!response && (
        response.type === 'opaqueredirect' ||
        response.redirected === true ||
        (response.status >= 300 && response.status < 400 && response.status !== 304) ||
        [400, 401, 403].includes(response.status));
}

/**
 * Creates the monitor of a page.
 * @param {object} options
 * @param {typeof globalThis.fetch} options.fetch - The browser's fetch.
 * @param {string} [options.stateUrl] - Answers whose session it is ({ signedIn, user }). Without it nothing is watched.
 * @param {string} [options.activityUrl] - A request to it counts as the person's activity.
 * @param {string} [options.user] - Who the page was made for.
 * @param {() => number} [options.now]
 * @param {(state: 'active' | 'ended' | 'other') => void} [options.onChange] - Shows or hides the notice.
 */
export function createSessionMonitor(options) {
    const { fetch, stateUrl, activityUrl, user, now = Date.now, onChange } = options;
    const endedHandlers = [];
    const resumedHandlers = [];

    // active, ended, or other when somebody else signed in meanwhile: the page is not theirs, so it stays stopped.
    /** @type {'active' | 'ended' | 'other'} */
    let state = 'active';
    let checking = null;
    let lastActivity = now();
    let activityTimer = null;

    const isEnded = () => state !== 'active';

    const run = (handlers) => handlers.forEach((handler) => {
        try {
            handler();
        } catch (error) {
            console.error(error);
        }
    });

    const setState = (/** @type {'active' | 'ended' | 'other'} */ next) => {
        if (next === state) {
            return;
        }

        const wasEnded = isEnded();

        state = next;
        onChange?.(state);

        if (isEnded() && !wasEnded) {
            run(endedHandlers);
        } else if (!isEnded()) {
            lastActivity = now();
            run(resumedHandlers);
        }
    };

    // Asks the server whether the session goes on, and resolves to whether it ended. An answer that doesn't come (the
    // device is offline) changes nothing.
    const check = () => {
        if (!stateUrl) {
            return Promise.resolve(false);
        }

        checking ??= fetch(stateUrl, {
            credentials: 'same-origin',
            cache: 'no-store',
            headers: { Accept: 'application/json', 'X-Requested-With': 'XMLHttpRequest' },
            signal: AbortSignal.timeout(checkTimeoutMs),
        })
            .then((response) => (response.ok ? response.json() : null))
            .then((answer) => {
                if (answer && typeof answer.signedIn === 'boolean') {
                    setState(!answer.signedIn ? 'ended' : answer.user === user ? 'active' : 'other');
                }
            })
            .catch(() => { /* no answer: nothing is known */ })
            .then(() => {
                checking = null;

                return isEnded();
            });

        return checking;
    };

    // The browser's fetch for a page's own requests. Once the session ended it answers 401 without a request, which is
    // what stops the polling; a refusal that has another reason is handed back as it came.
    const sessionFetch = async (url, init = {}) => {
        if (!stateUrl) {
            return fetch(url, init);
        }

        if (isEnded()) {
            return new Response(null, { status: 401 });
        }

        const headers = new Headers(init.headers);

        // Asks for a 401 in place of a redirect to the sign-in page.
        headers.set('X-Requested-With', 'XMLHttpRequest');

        const response = await fetch(url, { credentials: 'same-origin', ...init, headers, redirect: 'manual' });

        return isRefused(response) && await check() ? new Response(null, { status: 401 }) : response;
    };

    const reportActivity = () => {
        activityTimer = null;

        if (isEnded() || !activityUrl) {
            return;
        }

        lastActivity = now();
        sessionFetch(activityUrl, { method: 'POST' }).catch(() => { /* the next input tries again */ });
    };

    // The person did something that makes no request, such as typing: their session goes on. Reported at once, or a
    // minute after the last report, so the last input before a pause counts too.
    const activity = () => {
        if (activityTimer !== null || isEnded() || !activityUrl) {
            return;
        }

        const wait = lastActivity + activityIntervalMs - now();

        if (wait <= 0) {
            reportActivity();
        } else {
            activityTimer = setTimeout(reportActivity, wait);
        }
    };

    return {
        check,
        isEnded,
        fetch: sessionFetch,
        activity,

        onEnded: (handler) => {
            endedHandlers.push(handler);
        },

        onResumed: (handler) => {
            resumedHandlers.push(handler);
        },

        // Counts a person's input in an element as their activity. Input a script makes is not the person's.
        trackActivity: (element, events = ['input', 'change']) => {
            events.forEach((name) => element?.addEventListener(name, (event) => {
                if (event.isTrusted) {
                    activity();
                }
            }, { capture: true, passive: true }));
        },

        // Follows a SignalR connection: one that drops may have been closed with the session. It stops when the
        // session ended, and start() connects it again afterwards.
        followConnection: (connection, start) => {
            connection.onreconnecting(check);
            connection.onclose(check);
            endedHandlers.push(() => Promise.resolve(connection.stop()).catch(() => { /* already closed */ }));
            resumedHandlers.push(start);
        },

        // Checks the session before a form is sent, since an answer from the sign-in page loses what the person typed.
        guardForm: (form, onRefused) => {
            let passing = false;
            let waiting = false;

            form?.addEventListener('submit', (event) => {
                if (passing || !stateUrl) {
                    passing = false;

                    return;
                }

                event.preventDefault();
                event.stopImmediatePropagation();

                // A second click while the first is checked sends nothing twice.
                if (waiting) {
                    return;
                }

                waiting = true;
                check().then((ended) => {
                    waiting = false;

                    if (ended) {
                        onRefused?.();

                        return;
                    }

                    passing = true;
                    form.requestSubmit(event.submitter);
                    passing = false;
                });
            }, true);
        },
    };
}
