import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { activityIntervalMs, createSessionMonitor, isRefused } from '../../../src/Modules/CrestApps.OrchardCore.Resources/Assets/js/session/session-monitor.js';

// A page that stays open keeps asking the server after the person's session ended. It used to read each refusal as
// "nothing new", so it showed old data and an agent looked available with a phone that couldn't answer.

const stateUrl = '/api/crestapps/session';
const activityUrl = '/api/crestapps/session/activity';

// The site: whose session it is, and what it answers to everything else.
function createSite() {
    const site = { signedIn: true, user: 'ana', answer: () => new Response('{}', { status: 200 }), requests: [] };

    site.fetch = vi.fn(async (url, init) => {
        site.requests.push(String(url));

        return String(url) === stateUrl
            ? new Response(JSON.stringify({ signedIn: site.signedIn, user: site.signedIn ? site.user : null }), { status: 200 })
            : site.answer(url, init);
    });

    return site;
}

function createMonitor(site, options = {}) {
    return createSessionMonitor({ fetch: site.fetch, stateUrl, activityUrl, user: 'ana', ...options });
}

const refused = (status) => () => new Response(null, { status });

beforeEach(() => {
    vi.useFakeTimers();
});

afterEach(() => {
    vi.useRealTimers();
});

describe('isRefused', () => {
    it.each([
        [{ status: 401 }, true],
        [{ status: 403 }, true],
        [{ status: 400 }, true],
        [{ status: 302 }, true],
        [{ status: 0, type: 'opaqueredirect' }, true],
        [{ status: 200, redirected: true }, true],
        [{ status: 200 }, false],
        [{ status: 304 }, false],
        [{ status: 404 }, false],
        [{ status: 500 }, false],
    ])('reads %o as %s', (response, expected) => {
        expect(isRefused(response)).toBe(expected);
    });
});

describe('something a person sends', () => {
    it.each([
        [500, 1],
        [503, 0],
    ])('while the session state keeps answering %i is sent %i times', async (status, sent) => {
        const site = createSite();
        site.fetch = vi.fn(async () => new Response(null, { status }));
        const monitor = createMonitor(site);
        let submit = null;
        const form = {
            addEventListener: (name, handler) => {
                if (name === 'submit') {
                    submit = handler;
                }
            },
            removeEventListener: () => { },
            requestSubmit: vi.fn(),
        };

        monitor.guardForm(form);
        submit({ preventDefault: () => { }, stopImmediatePropagation: () => { } });
        await vi.advanceTimersByTimeAsync(10000);

        expect(form.requestSubmit).toHaveBeenCalledTimes(sent);
    });
});

describe('errors that did not come one after another', () => {
    it('do not let what a person sends out while the site restarts', async () => {
        const site = createSite();
        let status = 500;
        site.fetch = vi.fn(async () => new Response(null, { status }));
        const monitor = createMonitor(site);
        let submit = null;
        const form = {
            addEventListener: (name, handler) => {
                if (name === 'submit') {
                    submit = handler;
                }
            },
            removeEventListener: () => { },
            requestSubmit: vi.fn(),
        };

        monitor.guardForm(form);

        for (let answer = 0; answer < 3; answer++) {
            await monitor.check();
        }

        status = 503;
        await monitor.check();
        submit({ preventDefault: () => { }, stopImmediatePropagation: () => { } });
        await vi.advanceTimersByTimeAsync(10000);

        expect(form.requestSubmit).not.toHaveBeenCalled();
    });
});

describe('a page someone else signed in under', () => {
    it('stays theirs until its own person is back, also once the other session ended', async () => {
        const site = createSite();
        const monitor = createMonitor(site);

        site.user = 'ben';
        await monitor.check();
        expect(monitor.isSomeoneElse()).toBe(true);

        site.signedIn = false;
        await monitor.check();
        expect(monitor.isSomeoneElse()).toBe(true);

        site.signedIn = true;
        site.user = 'ana';
        await monitor.check();
        expect(monitor.isSomeoneElse()).toBe(false);
    });
});

describe('a request of a page', () => {
    it.each([401, 403, 400])('that is refused with %i after the session ended says so, and stops the ones after it', async (status) => {
        const site = createSite();
        const onChange = vi.fn();
        const onEnded = vi.fn();
        const monitor = createMonitor(site, { onChange });

        monitor.onEnded(onEnded);
        site.signedIn = false;
        site.answer = refused(status);

        expect((await monitor.fetch('/board/data')).status).toBe(401);
        expect((await monitor.fetch('/board/data')).status).toBe(401);

        expect(onChange.mock.calls).toEqual([['ended']]);
        expect(onEnded).toHaveBeenCalledTimes(1);
        expect(site.requests).toEqual(['/board/data', stateUrl]);
    });

    it('is not sent on to the sign-in page', async () => {
        const site = createSite();
        const monitor = createMonitor(site);

        await monitor.fetch('/board/data', { headers: { Accept: 'application/json' } });

        const init = site.fetch.mock.calls[0][1];

        expect(init.redirect).toBe('manual');
        expect(init.headers.get('X-Requested-With')).toBe('XMLHttpRequest');
        expect(init.headers.get('Accept')).toBe('application/json');
    });

    it('that is refused for another reason is handed back as it came', async () => {
        const site = createSite();
        const onChange = vi.fn();
        const monitor = createMonitor(site, { onChange });

        site.answer = refused(403);

        expect((await monitor.fetch('/board/data')).status).toBe(403);
        expect(monitor.isEnded()).toBe(false);
        expect(onChange).not.toHaveBeenCalled();
    });

    it('that fails on the network says nothing about the session', async () => {
        const site = createSite();
        const monitor = createMonitor(site);

        site.fetch.mockRejectedValue(new TypeError('offline'));

        await expect(monitor.fetch('/board/data')).rejects.toThrow('offline');
        await expect(monitor.check()).resolves.toBe(false);
    });

    it('goes out as it is when the page watches no session', async () => {
        const site = createSite();
        const monitor = createSessionMonitor({ fetch: site.fetch });

        site.answer = refused(401);

        expect((await monitor.fetch('/board/data', { method: 'POST' })).status).toBe(401);
        expect(site.fetch.mock.calls).toEqual([['/board/data', { method: 'POST' }]]);
    });
});

describe('signing in again', () => {
    it('resumes the page, when it is the same person', async () => {
        const site = createSite();
        const onChange = vi.fn();
        const onResumed = vi.fn();
        const monitor = createMonitor(site, { onChange });

        monitor.onResumed(onResumed);
        site.signedIn = false;
        await monitor.check();
        site.signedIn = true;
        await monitor.check();

        expect(onChange.mock.calls).toEqual([['ended'], ['active']]);
        expect(onResumed).toHaveBeenCalledTimes(1);
        expect((await monitor.fetch('/board/data')).status).toBe(200);
    });

    it('keeps the page stopped, when it is somebody else', async () => {
        const site = createSite();
        const onChange = vi.fn();
        const onResumed = vi.fn();
        const monitor = createMonitor(site, { onChange });

        monitor.onResumed(onResumed);
        site.signedIn = false;
        await monitor.check();
        site.signedIn = true;
        site.user = 'ben';
        await monitor.check();

        expect(onChange.mock.calls).toEqual([['ended'], ['other']]);
        expect(onResumed).not.toHaveBeenCalled();
        expect((await monitor.fetch('/board/data')).status).toBe(401);
    });
});

describe('activity', () => {
    const typed = (element) => element.handlers.input({ isTrusted: true });

    function createElement() {
        const element = { handlers: {}, addEventListener: (name, handler) => { element.handlers[name] = handler; } };

        return element;
    }

    it('is reported now and then while the person types, and not when they stop', async () => {
        const site = createSite();
        const monitor = createMonitor(site);
        const form = createElement();

        monitor.trackActivity(form);

        // Two and a half intervals.
        for (let second = 0; second * 1000 < activityIntervalMs * 2.5; second++) {
            typed(form);
            await vi.advanceTimersByTimeAsync(1000);
        }

        await vi.advanceTimersByTimeAsync(activityIntervalMs * 30);

        // After one and two intervals of typing, and once for what was typed after that.
        expect(site.requests).toEqual([activityUrl, activityUrl, activityUrl]);
    });

    it('is not what a script writes in a field', async () => {
        const site = createSite();
        const monitor = createMonitor(site);
        const form = createElement();

        monitor.trackActivity(form);
        form.handlers.input({ isTrusted: false });
        await vi.advanceTimersByTimeAsync(activityIntervalMs * 2);

        expect(site.requests).toEqual([]);
    });
});

describe('a live connection', () => {
    it('stops with the session and connects again after the person signed in', async () => {
        const site = createSite();
        const monitor = createMonitor(site);
        const handlers = {};
        const connection = {
            onreconnecting: (handler) => { handlers.reconnecting = handler; },
            onclose: (handler) => { handlers.close = handler; },
            stop: vi.fn(async () => {}),
        };
        const start = vi.fn();

        monitor.followConnection(connection, start);

        // The network dropped: the session goes on, and so does the connection's own reconnecting.
        await handlers.reconnecting();
        expect(connection.stop).not.toHaveBeenCalled();

        site.signedIn = false;
        await handlers.reconnecting();
        expect(connection.stop).toHaveBeenCalledTimes(1);
        expect(start).not.toHaveBeenCalled();

        site.signedIn = true;
        await monitor.check();
        expect(start).toHaveBeenCalledTimes(1);
    });
});

describe('a connection that closed for good', () => {
    // SignalR's own reconnecting gives up after a few tries.
    function createConnection() {
        const connection = {
            state: 'Disconnected',
            onreconnecting: () => { },
            onclose: (handler) => { connection.close = handler; },
            stop: vi.fn(async () => { connection.state = 'Disconnected'; }),
        };

        return connection;
    }

    it('is started again for as long as it takes, while the session goes on', async () => {
        const site = createSite();
        const connection = createConnection();
        let reachable = false;
        const start = vi.fn(async () => { connection.state = reachable ? 'Connected' : 'Disconnected'; });

        createMonitor(site).followConnection(connection, start);
        connection.close();
        await vi.advanceTimersByTimeAsync(95000);
        expect(start).toHaveBeenCalledTimes(3);

        reachable = true;
        await vi.advanceTimersByTimeAsync(300000);
        expect(start).toHaveBeenCalledTimes(4);
    });

    it('stays closed when its session ended', async () => {
        const site = createSite();
        const connection = createConnection();
        const start = vi.fn(async () => { });

        createMonitor(site).followConnection(connection, start);
        site.signedIn = false;
        connection.close();
        await vi.advanceTimersByTimeAsync(300000);

        expect(start).not.toHaveBeenCalled();
    });

    it('is started once by the function it hands back, and again when that failed', async () => {
        const site = createSite();
        const connection = createConnection();
        const start = vi.fn(async () => { });

        await createMonitor(site).followConnection(connection, start)();
        expect(start).toHaveBeenCalledTimes(1);

        await vi.advanceTimersByTimeAsync(31000);
        expect(start).toHaveBeenCalledTimes(2);
    });
});

describe('a page that watches its session', () => {
    it('learns that it ended once the network is back, though nothing else asks', async () => {
        const site = createSite();
        const onChange = vi.fn();
        const monitor = createMonitor(site, { onChange });
        const answer = site.fetch;
        let online = false;

        monitor.watch();
        site.fetch.mockImplementation(async () => { throw new TypeError('Failed to fetch'); });

        // The connection dropped with the network, and the one check it causes gets no answer.
        await monitor.check();
        site.signedIn = false;
        await vi.advanceTimersByTimeAsync(60000);
        expect(onChange).not.toHaveBeenCalled();

        online = true;
        answer.mockImplementation(async () => new Response(JSON.stringify({ signedIn: !online, user: null }), { status: 200 }));
        await vi.advanceTimersByTimeAsync(10000);
        expect(onChange).toHaveBeenCalledExactlyOnceWith('ended');
    });

    it('asks once a minute while the session goes on', async () => {
        const site = createSite();

        createMonitor(site).watch();
        await vi.advanceTimersByTimeAsync(600000);

        expect(site.requests.length).toBeGreaterThanOrEqual(8);
        expect(site.requests.length).toBeLessThanOrEqual(10);
        expect(new Set(site.requests)).toEqual(new Set([stateUrl]));
    });

    it('goes on by itself after the person signed in elsewhere, as a wallboard nobody touches must', async () => {
        const site = createSite();
        const onResumed = vi.fn();
        const monitor = createMonitor(site);

        monitor.onResumed(onResumed);
        monitor.watch();
        site.signedIn = false;
        await monitor.check();
        expect(monitor.isEnded()).toBe(true);

        site.signedIn = true;
        await vi.advanceTimersByTimeAsync(40000);
        expect(onResumed).toHaveBeenCalledTimes(1);
    });

    it('asks when the person comes back in any state, but not on every change of window', async () => {
        const site = createSite();
        const monitor = createMonitor(site);

        monitor.lookAgain();
        expect(site.requests).toEqual([]);

        await vi.advanceTimersByTimeAsync(5000);
        monitor.lookAgain();
        monitor.lookAgain();
        await vi.advanceTimersByTimeAsync(0);
        expect(site.requests).toEqual([stateUrl]);

        site.signedIn = false;
        await monitor.check();
        site.signedIn = true;
        monitor.lookAgain();
        await vi.advanceTimersByTimeAsync(0);
        expect(monitor.isEnded()).toBe(false);
    });
});

describe('a guarded form', () => {
    function createForm() {
        const form = {
            sent: 0,
            handlers: {},
            addEventListener: (name, handler) => { form.handlers[name] = handler; },
            removeEventListener: (name) => { delete form.handlers[name]; },
            requestSubmit: () => form.submit(),
            submit: () => {
                let prevented = false;

                form.handlers.submit({ submitter: null, preventDefault: () => { prevented = true; }, stopImmediatePropagation: () => { } });
                form.sent += prevented ? 0 : 1;
            },
        };

        return form;
    }

    it('is sent while the session goes on', async () => {
        const site = createSite();
        const form = createForm();

        createMonitor(site).guardForm(form);

        // Clicked twice, sent once.
        form.submit();
        form.submit();
        await vi.advanceTimersByTimeAsync(0);

        expect(form.sent).toBe(1);
    });

    it('stays on the page once the session ended, and is sent after the person signed in', async () => {
        const site = createSite();
        const form = createForm();
        const onRefused = vi.fn();

        createMonitor(site).guardForm(form, onRefused);
        site.signedIn = false;
        form.submit();
        await vi.advanceTimersByTimeAsync(0);

        expect(form.sent).toBe(0);
        expect(onRefused).toHaveBeenCalledTimes(1);

        site.signedIn = true;
        form.submit();
        await vi.advanceTimersByTimeAsync(0);

        expect(form.sent).toBe(1);
    });

    it('waits while nobody answers, such as right after sleep', async () => {
        const site = createSite();
        const form = createForm();
        const onRefused = vi.fn();
        const answer = site.fetch.getMockImplementation();

        createMonitor(site).guardForm(form, onRefused);
        site.signedIn = false;
        site.fetch.mockRejectedValue(new TypeError('Failed to fetch'));
        form.submit();
        await vi.advanceTimersByTimeAsync(10000);

        expect(form.sent).toBe(0);
        expect(onRefused).not.toHaveBeenCalled();

        site.fetch.mockImplementation(answer);
        await vi.advanceTimersByTimeAsync(3000);

        expect(form.sent).toBe(0);
        expect(onRefused).toHaveBeenCalledTimes(1);
    });
});
