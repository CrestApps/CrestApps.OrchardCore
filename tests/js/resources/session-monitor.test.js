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

    it('is reported once a minute while the person types, and not when they stop', async () => {
        const site = createSite();
        const monitor = createMonitor(site);
        const form = createElement();

        monitor.trackActivity(form);

        for (let second = 0; second < 150; second++) {
            typed(form);
            await vi.advanceTimersByTimeAsync(1000);
        }

        await vi.advanceTimersByTimeAsync(activityIntervalMs * 30);

        // After one and two minutes of typing, and once for what was typed after that.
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

describe('a guarded form', () => {
    function createForm() {
        const form = {
            sent: 0,
            addEventListener: (_, handler) => { form.handler = handler; },
            requestSubmit: () => form.submit(),
            submit: () => {
                let prevented = false;

                form.handler({ submitter: null, preventDefault: () => { prevented = true; }, stopImmediatePropagation: () => { } });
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
});
