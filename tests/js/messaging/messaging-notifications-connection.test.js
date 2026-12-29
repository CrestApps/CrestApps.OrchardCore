// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

// The script runs on every admin page but the inbox, and is how an agent there hears that a customer wrote.

let connection;
let reachable;

class HubConnectionBuilder {
    withUrl() { return this; }

    withAutomaticReconnect() { return this; }

    configureLogging() { return this; }

    build() { return connection; }
}

beforeEach(async () => {
    vi.useFakeTimers();
    reachable = true;
    connection = {
        state: 'Disconnected',
        on: vi.fn(),
        onreconnected: vi.fn(),
        onreconnecting: vi.fn(),
        onclose: (handler) => { connection.close = () => { connection.state = 'Disconnected'; handler(); }; },
        start: vi.fn(async () => {
            if (!reachable) {
                throw new Error('No connection');
            }

            connection.state = 'Connected';
        }),
        stop: vi.fn(async () => { connection.state = 'Disconnected'; }),
    };
    vi.stubGlobal('signalR', { HubConnectionBuilder });
    vi.stubGlobal('fetch', vi.fn(async () => new Response('{"count":0}', { status: 200 })));
    document.body.innerHTML = '<div data-messaging-notifications data-hub-url="/hub" data-attention-url="/attention"></div>';
    vi.resetModules();
});

afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
});

const load = () => import('../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging/Assets/js/messaging-notifications.js');

describe('the notifications of new messages', () => {
    it.each([
        ['the page loaded during it', async () => {
            reachable = false;
            await load();
        }],
        ['the connection closed for good', async () => {
            await load();
            await vi.advanceTimersByTimeAsync(0);
            reachable = false;
            connection.close();
        }],
    ])('come back after an outage of half an hour (%s)', async (_, breakConnection) => {
        await breakConnection();
        await vi.advanceTimersByTimeAsync(30 * 60000);
        expect(connection.state).toBe('Disconnected');

        reachable = true;
        await vi.advanceTimersByTimeAsync(60000);

        expect(connection.state).toBe('Connected');
    });

    it('are asked for once while the connection is up', async () => {
        await load();
        await vi.advanceTimersByTimeAsync(10 * 60000);

        expect(connection.start).toHaveBeenCalledTimes(1);
    });
});
