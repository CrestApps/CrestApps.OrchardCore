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

// How often a person's input is reported while they keep typing or clicking. Often enough for the shortest idle limit
// there is, a minute.
export const activityIntervalMs = 15000;

const checkTimeoutMs = 10000;

// How often an open page looks at the session on its own: every minute while it goes on, sooner once it ended, so a page
// nobody returns to goes on by itself after a sign-in elsewhere, and sooner still when the last look got no answer, such
// as after sleep or an outage.
const tickMs = 10000;
const activeIntervalMs = 60000;
const endedIntervalMs = 30000;

// A person who switches between windows asks no more often than this.
const lookAgainMs = 5000;

// What a person sent while nobody answered waits this long before the session is checked again.
const askAgainMs = 3000;

// After this many answers in a row that are errors, what a person sends goes out without waiting for the session state.
const errorsBeforeSending = 3;

// How long a dropped connection waits before it is started again.
const restartMs = 30000;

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
    let lastCheck = now();
    let lastAnswer = now();
    let answers = 0;
    let errors = 0;
    let someoneElse = false;
    let nextCheck = now() + activeIntervalMs;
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
        // The other person's session ending doesn't make the page theirs who opened it again.
        if (next !== 'ended') {
            someoneElse = next === 'other';
        }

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
    // device is offline) changes nothing, and is asked for again soon where the page watches its session.
    const check = () => {
        if (!stateUrl) {
            return Promise.resolve(false);
        }

        let answered = false;

        lastCheck = now();
        checking ??= fetch(stateUrl, {
            credentials: 'same-origin',
            cache: 'no-store',
            headers: { Accept: 'application/json', 'X-Requested-With': 'XMLHttpRequest' },
            signal: AbortSignal.timeout(checkTimeoutMs),
        })
            .then((response) => {
                if (response.ok) {
                    return response.json();
                }

                // A gateway's answer while the site restarts is waited out: what is sent then would be lost.
                if (![502, 503, 504].includes(response.status)) {
                    errors++;
                } else {
                    errors = 0;
                }

                return null;
            })
            .then((answer) => {
                if (answer && typeof answer.signedIn === 'boolean') {
                    answered = true;
                    answers++;
                    errors = 0;
                    lastAnswer = now();
                    setState(!answer.signedIn ? 'ended' : answer.user === user ? 'active' : 'other');
                }
            })
            .catch(() => {
                // No answer: nothing is known, and errors before and after it did not come one after another.
                errors = 0;
            })
            .then(() => {
                checking = null;
                nextCheck = now() + (!answered ? 0 : isEnded() ? endedIntervalMs : activeIntervalMs);

                return isEnded();
            });

        return checking;
    };

    // Checks the session for something the person is about to send, and asks until an answer comes: right after sleep the
    // network isn't back yet, and what is sent then is lost if the session did end. Resolves to 'active', 'ended', or
    // 'changed' when the person went on writing in the area meanwhile, so nothing half written is sent.
    const checkBeforeSending = async (area) => {
        let changed = false;
        const onInput = () => {
            changed = true;
        };

        area?.addEventListener('input', onInput, true);

        try {
            for (;;) {
                const before = answers;

                if (await check()) {
                    return 'ended';
                }

                // The address may answer with errors for good, such as behind a proxy that blocks it: what the person sends
                // then goes out, and its own answer says whether it was taken.
                if (answers !== before || errors >= errorsBeforeSending) {
                    return changed ? 'changed' : 'active';
                }

                await new Promise((resolve) => {
                    setTimeout(resolve, askAgainMs);
                });

                if (changed) {
                    return 'changed';
                }
            }
        } finally {
            area?.removeEventListener('input', onInput, true);
        }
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
        sessionFetch(activityUrl, { method: 'POST' }).then((response) => {
            if (response.ok) {
                lastAnswer = now();
            }
        }).catch(() => { /* the next input tries again */ });
    };

    // The person did something that makes no request, such as typing: their session goes on. Reported at once, or some
    // seconds after the last report, so the last input before a pause counts too.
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

    // Keeps looking at the session while the page is open. A request that was refused, or a connection that dropped, is
    // only the first sign of its end: the answer may not come then, and a page may ask for nothing itself.
    const watch = () => {
        if (stateUrl) {
            setInterval(() => {
                if (now() >= nextCheck) {
                    check();
                }
            }, tickMs);
        }
    };

    // The person came back to the page, or the device to the network.
    const lookAgain = () => {
        if (isEnded() || now() - lastCheck >= lookAgainMs) {
            check();
        }
    };

    return {
        check,
        isEnded,
        isSomeoneElse: () => someoneElse,
        watch,
        lookAgain,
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
        // session ended and starts again afterwards. SignalR gives up on a connection after a few tries, so one that
        // closed while the session goes on is started again too. start() connects, and deals with its own failure;
        // returns what starts the connection and keeps trying.
        followConnection: (connection, start) => {
            let restartTimer = null;

            const isDown = () => connection.state === 'Disconnected' || connection.state === 'Disconnecting';

            const restartLater = () => {
                restartTimer ??= setTimeout(async () => {
                    restartTimer = null;

                    if (!isEnded() && isDown()) {
                        await connect();
                    }
                }, restartMs);
            };

            const connect = async () => {
                await start();

                if (!isEnded() && isDown()) {
                    restartLater();
                }
            };

            connection.onreconnecting(check);
            connection.onclose(() => check().then((ended) => {
                if (!ended) {
                    restartLater();
                }
            }));
            endedHandlers.push(() => {
                clearTimeout(restartTimer);
                restartTimer = null;
                Promise.resolve(connection.stop()).catch(() => { /* already closed */ });
            });
            resumedHandlers.push(connect);

            return connect;
        },

        // Keeps what the person wrote in a box that a script sends, such as a chat's: the script clears the box and
        // sends it over a connection that ended with the session. Enter in the box and a click on the button wait for
        // the answer unless one just came, and go on as they were when the session didn't end. Without an answer the
        // text stays in the box.
        guardSend: (input, button, onRefused) => {
            let passing = false;
            let waiting = false;

            const hold = (event, replay) => {
                if (passing || !stateUrl || (!isEnded() && now() - lastAnswer < lookAgainMs)) {
                    return;
                }

                event.preventDefault();
                event.stopImmediatePropagation();

                // A second press while the first is checked sends nothing twice.
                if (waiting) {
                    return;
                }

                waiting = true;
                checkBeforeSending(input).then((answer) => {
                    waiting = false;

                    if (answer === 'ended') {
                        onRefused?.();
                    }

                    if (answer !== 'active') {
                        return;
                    }

                    passing = true;
                    replay();
                    passing = false;
                });
            };

            input?.addEventListener('keydown', (event) => {
                if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
                    hold(event, () => input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', bubbles: true, cancelable: true })));
                }
            }, true);
            button?.addEventListener('click', (event) => hold(event, () => button.click()), true);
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
                checkBeforeSending(form).then((answer) => {
                    waiting = false;

                    if (answer === 'ended') {
                        onRefused?.();
                    }

                    if (answer !== 'active') {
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
