// @vitest-environment jsdom
import { afterEach, beforeEach, expect, it, vi } from 'vitest';

// The dispatch board said "Live" for as long as the page was open, though SignalR gives up on a dropped connection after
// a few tries: a dispatcher planned on a board that no longer changed.

const texts = { live: 'Live', refreshing: 'Updates every minute', signedOut: 'Signed out' };
const board = { title: 'Monday', zone: 'UTC', rows: [], visits: [], unscheduled: [], positions: [], fromUtc: '2026-12-28T00:00:00Z', nowUtc: null, firstHour: 0, lastHour: 24 };
let connection;
let loads;
let readable;
let unreachableAtFirst;

class FakeConnection {
    state = 'Disconnected';
    handlers = {};
    reachable = !unreachableAtFirst;

    on(name, handler) { this.handlers[name] = [handler]; }
    onreconnecting(handler) { (this.handlers.reconnecting ??= []).push(handler); }
    onreconnected(handler) { (this.handlers.reconnected ??= []).push(handler); }
    onclose(handler) { (this.handlers.close ??= []).push(handler); }
    fire(name) { this.handlers[name]?.forEach((handler) => handler()); }
    invoke() { return Promise.resolve(true); }
    stop() { return Promise.resolve(); }

    start() {
        if (!this.reachable) {
            return Promise.reject(new Error('unreachable'));
        }

        this.state = 'Connected';

        return Promise.resolve();
    }
}

const label = () => document.querySelector('[data-board-live]').textContent;

beforeEach(() => {
    vi.useFakeTimers();
    loads = 0;
    readable = true;
    unreachableAtFirst = false;
    vi.stubGlobal('fetch', vi.fn(async () => {
        loads++;

        return readable ? new Response(JSON.stringify(board), { status: 200 }) : new Response(null, { status: 503 });
    }));
    vi.stubGlobal('signalR', {
        HubConnectionBuilder: class {
            withUrl() { return this; }
            withAutomaticReconnect() { return this; }
            build() { return (connection = new FakeConnection()); }
        },
    });
    document.body.innerHTML = '<span data-board-live></span><div id="dispatch-board" data-hub-url="/hub" data-data-url="/data" data-day="2026-12-28"><div data-board-error></div><div data-board-timeline></div><span data-board-queue-count></span><div data-board-queue></div></div>';
    document.getElementById('dispatch-board').dataset.texts = JSON.stringify(texts);
    vi.resetModules();
});

afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
});

it('says that it refreshes every minute once the connection is gone, does so, and is live again when it is back', async () => {
    await import('../../../src/Modules/CrestApps.OrchardCore.Dispatch/Assets/js/dispatch-board.js');
    await vi.advanceTimersByTimeAsync(0);
    expect(label()).toBe('Live');

    // SignalR tried and gave up.
    connection.reachable = false;
    connection.state = 'Reconnecting';
    connection.fire('reconnecting');
    expect(label()).toBe('Updates every minute');
    connection.state = 'Disconnected';
    connection.fire('close');
    await vi.advanceTimersByTimeAsync(0);
    expect(label()).toBe('Updates every minute');

    loads = 0;
    await vi.advanceTimersByTimeAsync(125000);
    expect(loads).toBe(2);
    expect(label()).toBe('Updates every minute');

    // The network is back: what changed meanwhile is read at once, and the timer stops.
    connection.reachable = true;
    loads = 0;
    await vi.advanceTimersByTimeAsync(31000);
    expect(label()).toBe('Live');
    expect(loads).toBeGreaterThanOrEqual(1);

    loads = 0;
    await vi.advanceTimersByTimeAsync(180000);
    expect(loads).toBe(0);
});

it('is not live until it was read again after a dropped connection came back', async () => {
    await import('../../../src/Modules/CrestApps.OrchardCore.Dispatch/Assets/js/dispatch-board.js');
    await vi.advanceTimersByTimeAsync(0);
    expect(label()).toBe('Live');

    // The connection is back before the site answers again.
    connection.fire('reconnecting');
    readable = false;
    connection.fire('reconnected');
    await vi.advanceTimersByTimeAsync(1000);
    expect(label()).toBe('Updates every minute');

    // It goes on trying by itself.
    readable = true;
    await vi.advanceTimersByTimeAsync(60000);
    expect(label()).toBe('Live');
});

it('is not live once a change could not be read', async () => {
    await import('../../../src/Modules/CrestApps.OrchardCore.Dispatch/Assets/js/dispatch-board.js');
    await vi.advanceTimersByTimeAsync(0);

    readable = false;
    connection.fire('VisitChanged');
    await vi.advanceTimersByTimeAsync(1000);
    expect(label()).toBe('Updates every minute');
});

it('is read again when the first connection failed and a later one worked', async () => {
    unreachableAtFirst = true;
    await import('../../../src/Modules/CrestApps.OrchardCore.Dispatch/Assets/js/dispatch-board.js');
    await vi.advanceTimersByTimeAsync(0);
    expect(label()).toBe('Updates every minute');

    connection.reachable = true;
    loads = 0;
    await vi.advanceTimersByTimeAsync(31000);
    expect(label()).toBe('Live');
    expect(loads).toBe(1);
});
