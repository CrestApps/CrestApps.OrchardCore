// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createSessionMonitor } from '../../../src/Modules/CrestApps.OrchardCore.Resources/Assets/js/session/session-monitor.js';

// An AI chat sends its messages over a live connection, which closes when the person's session ends. The chat used to
// clear the box and send into nothing, and a person who only chatted was signed out in the middle of it.

const stateUrl = '/api/crestapps/session';
const activityUrl = '/api/crestapps/session/activity';
const sentTexts = [];
let signedIn;
let requests;
let reachable;
let focusNotice;

const input = () => document.getElementById('prompt');
const button = () => document.getElementById('send');
const press = (key, options = {}) => input().dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...options }));
const settle = () => vi.advanceTimersByTimeAsync(0);

// The chat app's own handling: Enter clicks the button, which sends the text and clears the box.
function startChat() {
    input().addEventListener('keydown', (event) => {
        if (event.key === 'Enter' && !event.shiftKey) {
            event.preventDefault();
            button().click();
        }
    });
    button().addEventListener('click', () => {
        if (input().value) {
            sentTexts.push(input().value);
            input().value = '';
        }
    });
}

async function render(attribute, config) {
    document.body.innerHTML = `<div id="messages"></div><textarea id="prompt"></textarea><button id="send">Send</button><div id="config" ${attribute}></div><input id="setting">`;
    document.getElementById('config').setAttribute(attribute, JSON.stringify(config));
    startChat();

    const monitor = createSessionMonitor({ fetch: globalThis.fetch, stateUrl, activityUrl, user: 'ana' });

    focusNotice = vi.fn();
    window.crestAppsSession = { ...monitor, guardSend: (box, send) => monitor.guardSend(box, send, focusNotice) };
    vi.resetModules();
    await import('../../../src/Modules/CrestApps.OrchardCore.Resources/Assets/js/chat-session.js');

    return monitor;
}

const chatConfig = { inputElementSelector: '#prompt', sendButtonElementSelector: '#send', chatContainerElementSelector: '#messages' };

beforeEach(() => {
    vi.useFakeTimers();
    signedIn = true;
    reachable = true;
    requests = [];
    sentTexts.length = 0;
    vi.stubGlobal('fetch', vi.fn(async (url) => {
        requests.push(url);

        if (!reachable) {
            throw new TypeError('Failed to fetch');
        }

        return url === stateUrl
            ? new Response(JSON.stringify({ signedIn, user: signedIn ? 'ana' : null }), { status: 200 })
            : new Response(null, { status: signedIn ? 204 : 401 });
    }));
});

afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
    delete window.crestAppsSession;
});

describe('a message in a chat', () => {
    it.each([
        ['data-coreai-chat-config', chatConfig],
        ['data-coreai-chat-widget-config', { chatConfig }],
        ['data-chat-interaction-config', chatConfig],
    ])('stays in the box of %s when the session ended, and is sent after the person signed in', async (attribute, config) => {
        const monitor = await render(attribute, config);

        await vi.advanceTimersByTimeAsync(20000);
        signedIn = false;
        input().value = 'Where is my order?';
        press('Enter');
        await settle();

        expect(sentTexts).toEqual([]);
        expect(input().value).toBe('Where is my order?');
        expect(focusNotice).toHaveBeenCalledTimes(1);

        // The button too, once the page knows.
        button().click();
        await settle();
        expect(sentTexts).toEqual([]);

        signedIn = true;
        await monitor.check();
        press('Enter');
        await settle();
        expect(sentTexts).toEqual(['Where is my order?']);
    });

    it('is sent once while the session goes on, however often Enter is pressed', async () => {
        await render('data-coreai-chat-config', chatConfig);
        await vi.advanceTimersByTimeAsync(20000);
        input().value = 'Hello';
        press('Enter');
        press('Enter');
        await settle();

        expect(sentTexts).toEqual(['Hello']);
    });

    it.each([
        [true, ['Hello']],
        [false, []],
    ])('stays in the box while nobody answers, such as right after sleep (still signed in: %s)', async (goesOn, sent) => {
        await render('data-coreai-chat-config', chatConfig);
        await vi.advanceTimersByTimeAsync(20000);
        reachable = false;
        input().value = 'Hello';
        press('Enter');
        await vi.advanceTimersByTimeAsync(10000);

        expect(sentTexts).toEqual([]);
        expect(input().value).toBe('Hello');

        reachable = true;
        signedIn = goesOn;
        await vi.advanceTimersByTimeAsync(3000);
        expect(sentTexts).toEqual(sent);
        expect(input().value).toBe(goesOn ? '' : 'Hello');
        expect(focusNotice).toHaveBeenCalledTimes(goesOn ? 0 : 1);
    });

    it('is not sent half written when the person went on typing before an answer came', async () => {
        await render('data-coreai-chat-config', chatConfig);
        await vi.advanceTimersByTimeAsync(20000);
        reachable = false;
        input().value = 'Hello';
        press('Enter');
        await vi.advanceTimersByTimeAsync(1000);
        input().value = 'Hello, where is';
        input().dispatchEvent(new Event('input', { bubbles: true }));
        reachable = true;
        await vi.advanceTimersByTimeAsync(10000);

        expect(sentTexts).toEqual([]);
        expect(input().value).toBe('Hello, where is');
    });

    it('is not sent with what the person typed while the answer was on its way', async () => {
        await render('data-coreai-chat-config', chatConfig);
        await vi.advanceTimersByTimeAsync(20000);
        input().value = 'Hello';
        press('Enter');
        input().value = 'Hello, wh';
        input().dispatchEvent(new Event('input', { bubbles: true }));
        await settle();

        expect(sentTexts).toEqual([]);
        expect(input().value).toBe('Hello, wh');

        press('Enter');
        await settle();
        expect(sentTexts).toEqual(['Hello, wh']);
    });

    it('is not held for a new line', async () => {
        await render('data-coreai-chat-config', chatConfig);
        await vi.advanceTimersByTimeAsync(20000);
        press('Enter', { shiftKey: true });
        await settle();

        expect(requests).toEqual([]);
    });
});

describe('the connection of a chat', () => {
    it.each([
        ['data-coreai-chat-config', '__coreAIChatApp', 'reloadCurrentSession'],
        ['data-chat-interaction-config', '__chatInteractionApp', 'reloadCurrentInteraction'],
    ])('of %s closes with the session and comes back with it', async (attribute, property, reload) => {
        const monitor = await render(attribute, chatConfig);
        const chat = { isSessionStarted: true, connection: { stop: vi.fn(async () => { }), start: vi.fn(async () => { }) }, [reload]: vi.fn() };

        // The chat starts after the script ran.
        document.getElementById('config')[property] = chat;
        signedIn = false;
        await monitor.check();
        expect(chat.connection.stop).toHaveBeenCalledTimes(1);
        expect(chat.connection.start).not.toHaveBeenCalled();

        signedIn = true;
        await monitor.check();
        await settle();
        expect(chat.connection.start).toHaveBeenCalledTimes(1);
        expect(chat[reload]).toHaveBeenCalledTimes(1);
    });
});

it('leaves a visitor\'s chat alone', async () => {
    document.body.innerHTML = '<textarea id="prompt"></textarea><button id="send"></button>';
    document.body.insertAdjacentHTML('beforeend', `<div data-coreai-chat-config='${JSON.stringify(chatConfig)}'></div>`);
    startChat();
    vi.resetModules();
    await import('../../../src/Modules/CrestApps.OrchardCore.Resources/Assets/js/chat-session.js');
    input().value = 'Hello';
    press('Enter');

    expect(sentTexts).toEqual(['Hello']);
});
