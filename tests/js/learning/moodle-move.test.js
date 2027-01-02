// @vitest-environment node
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { JSDOM, VirtualConsole } from 'jsdom';
import { beforeEach, describe, expect, it } from 'vitest';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');
const read = file => fs.readFileSync(path.join(repo, 'src/Modules', file), 'utf8');
const uploadScript = read('CrestApps.OrchardCore.ContentTransfer/Assets/scripts/chunked-upload.js');
const moveScript = read('CrestApps.OrchardCore.Learning.Moodle/Assets/js/moodle-move.js');
const settle = () => new Promise(resolve => setTimeout(resolve, 20));

async function open(html) {
    const window = new JSDOM(`<!doctype html><html><body>${html}</body></html>`, {
        runScripts: 'outside-only',
        url: 'https://site.example/admin/learning/moodle',
        virtualConsole: new VirtualConsole(),
    }).window;

    // The scripts of a page run when it is read to its end.
    if (window.document.readyState === 'loading') {
        await new Promise(resolve => window.document.addEventListener('DOMContentLoaded', resolve, { once: true }));
    }

    return window;
}

/** Answers each request of an upload with what the test says, and keeps what was sent. */
function fakeRequests(window, answer) {
    const sent = [];

    window.XMLHttpRequest = class {
        constructor() {
            this.headers = {};
            this.listeners = {};
            this.upload = { addEventListener: () => {} };
        }

        addEventListener(name, listener) {
            this.listeners[name] = listener;
        }

        open(method, url) {
            this.url = url;
        }

        setRequestHeader(name, value) {
            this.headers[name] = value;
        }

        send(data) {
            sent.push({ url: this.url, headers: this.headers, data });
            const { status, body } = answer(sent.length, data);
            this.status = status;
            this.responseText = body;
            queueMicrotask(() => this.listeners[status === 0 ? 'error' : 'load']());
        }
    };

    return sent;
}

describe('a file that is sent in parts', () => {
    let window;
    let form;

    beforeEach(async () => {
        window = await open('<form><input name="sourceId" value="s1"></form>');
        window.crypto.randomUUID ??= () => 'an-id';
        form = window.document.querySelector('form');
        window.eval(uploadScript);
    });

    const send = (content, answer) => new Promise(resolve => {
        const sent = fakeRequests(window, answer);

        window.chunkedUpload.send({
            form,
            file: new window.File([content], 'course.mbz'),
            fieldName: 'file',
            url: '/upload',
            maxChunkSize: 4,
            onSuccess: response => resolve({ sent, response }),
            onError: xhr => resolve({ sent, failed: xhr.status }),
        });
    });

    it('sends every byte once, in order, under one upload id', async () => {
        const { sent, response } = await send('0123456789', number => ({ status: 200, body: JSON.stringify({ part: number }) }));

        expect(sent.map(request => request.headers['Content-Range'])).toEqual(['bytes 0-3/10', 'bytes 4-7/10', 'bytes 8-9/10']);
        expect(new Set(sent.map(request => request.data.get('__chunkedFileUploadId'))).size).toBe(1);
        expect(sent[0].data.get('sourceId')).toBe('s1');
        expect(sent.map(request => request.data.get('file').size)).toEqual([4, 4, 2]);
        expect(response).toEqual({ part: 3 });
    });

    it('sends a small file whole', async () => {
        const { sent } = await send('0123', () => ({ status: 200, body: '{}' }));

        expect(sent).toHaveLength(1);
        expect(sent[0].headers).toEqual({});
    });

    it('stops at the first part that is refused', async () => {
        const { sent, failed } = await send('0123456789', number => ({ status: number === 2 ? 413 : 200, body: '{}' }));

        expect(sent).toHaveLength(2);
        expect(failed).toBe(413);
    });

    it('takes a sign-in page for a failure', async () => {
        const { sent, failed } = await send('0123456789', () => ({ status: 200, body: '<html>Log in</html>' }));

        expect(sent).toHaveLength(1);
        expect(failed).toBe(200);
    });
});

describe('a file whose upload goes on after a lost connection', () => {
    let window;

    beforeEach(async () => {
        window = await open('<form></form>');
        window.eval(uploadScript);

        // The waits between two tries are no part of what is tested.
        window.setTimeout = work => queueMicrotask(work);
    });

    const send = (received, answer) => new Promise(resolve => {
        const sent = fakeRequests(window, answer);
        let interruptions = 0;
        const ranges = () => sent.map(request => request.headers['Content-Range']);

        window.chunkedUpload.send({
            form: window.document.querySelector('form'),
            file: new window.File(['0123456789'], 'site.vol'),
            fieldName: 'file',
            url: '/upload',
            maxChunkSize: 4,
            uploadId: 'mine',
            received: () => Promise.resolve(received()),
            onInterrupted: () => interruptions++,
            onSuccess: () => resolve({ ranges: ranges(), ids: sent.map(request => request.data.get('__chunkedFileUploadId')), interruptions }),
            onError: xhr => resolve({ ranges: ranges(), failed: xhr.status, interruptions }),
        });
    });

    it('begins where an earlier try stopped', async () => {
        const { ranges, ids } = await send(() => 4, () => ({ status: 200, body: '{}' }));

        expect(ranges).toEqual(['bytes 4-7/10', 'bytes 8-9/10']);
        expect(ids).toEqual(['mine', 'mine']);
    });

    it('asks again how much arrived when the connection is lost, and goes on from there', async () => {
        let arrived = 0;
        const { ranges, interruptions } = await send(() => arrived, number => {
            arrived = number === 1 ? 4 : arrived;

            return number === 2 ? { status: 0, body: '' } : { status: 200, body: '{}' };
        });

        expect(ranges).toEqual(['bytes 0-3/10', 'bytes 4-7/10', 'bytes 4-7/10', 'bytes 8-9/10']);
        expect(interruptions).toBe(1);
    });

    it('sends the end again when all of it had arrived, as its answer is the one of the file', async () => {
        const { ranges } = await send(() => 10, () => ({ status: 200, body: '{}' }));

        expect(ranges).toEqual(['bytes 9-9/10']);
    });

    it('gives up after a number of tries, and at once when the file is refused', async () => {
        const lost = await send(() => 0, () => ({ status: 503, body: '' }));
        const refused = await send(() => 0, () => ({ status: 400, body: '{}' }));

        expect(lost.failed).toBe(503);
        expect(lost.ranges).toHaveLength(11);
        expect(refused).toEqual({ ranges: ['bytes 0-3/10'], failed: 400, interruptions: 0 });
    });
});

describe('the upload of a package', () => {
    const messages = { waiting: 'Waiting', uploading: '{0}%', checking: 'Checking', interrupted: 'Lost', added: 'Here', noManifest: 'No manifest', oneManifest: 'One manifest', otherPackage: 'Other', tooLarge: 'Too large', missing: '{0} of {1} missing', failed: 'Failed' };

    async function choose(names, config, state, answer = () => ({ status: 200, body: '{}' })) {
        const window = await open(`<form action="/packages" data-moodle-package-upload data-config='${JSON.stringify({ maxFileSize: 10, maxChunkSize: 100, messages, ...config })}'>
            <input type="file" name="file" multiple><button type="submit">Upload</button><ul data-moodle-upload-files></ul>
            <div class="d-none" data-moodle-upload-error></div><a class="d-none" data-moodle-upload-continue>Continue</a></form>`);
        const document = window.document;
        const posted = [];
        window.fetch = (url, options) => {
            posted.push(`${options.method || 'GET'} ${url}`);

            return Promise.resolve({ ok: true, redirected: false, json: () => Promise.resolve(state) });
        };
        const sent = fakeRequests(window, (number, data) => answer(data.get('file').name));
        window.eval(uploadScript);
        window.eval(moveScript);
        Object.defineProperty(document.querySelector('input[type="file"]'), 'files', { value: names.map(([name, content]) => new window.File([content], name)) });
        document.querySelector('form').dispatchEvent(new window.Event('submit', { cancelable: true }));
        await settle();

        return { document, posted, sent, lines: [...document.querySelectorAll('li')].map(line => line.textContent), error: document.querySelector('[data-moodle-upload-error]').textContent };
    }

    const state = {
        url: '/move/s1',
        uploadUrl: '/upload/p1',
        stateUrl: '/state/p1',
        volumes: [
            { name: 'p.001.moodle.vol', uploadId: 'u1', received: 0, isStored: false },
            { name: 'p.002.moodle.vol', uploadId: 'u2', received: 0, isStored: true },
            { name: 'p.003.moodle.vol', uploadId: 'u3', received: 0, isStored: false },
        ],
    };

    it('sends the manifest first, and then only what is missing and belongs to it', async () => {
        const { document, posted, sent, lines, error } = await choose([['p.001.moodle.vol', 'abc'], ['p.002.moodle.vol', 'abc'], ['q.001.moodle.vol', 'abc'], ['p.003.moodle.vol', '12345678901'], ['p.moodle.json', '{}']], {}, state);

        expect(posted[0]).toBe('POST https://site.example/packages');
        expect(sent.map(request => [request.url, request.data.get('file').name, request.data.get('__chunkedFileUploadId')])).toEqual([['/upload/p1', 'p.001.moodle.vol', 'u1']]);
        expect(lines).toEqual(['p.001.moodle.volHere', 'p.002.moodle.volHere', 'q.001.moodle.volOther', 'p.003.moodle.volToo large']);
        expect(error).toBe('2 of 3 missing');
        expect(document.querySelector('[data-moodle-upload-continue]').getAttribute('href')).toBe('/move/s1');
        expect(document.querySelector('button').disabled).toBe(false);
    });

    it('asks for the manifest of a new package, and not for one whose files are still missing', async () => {
        const fresh = await choose([['p.001.moodle.vol', 'abc']], {}, state);
        const known = await choose([['p.001.moodle.vol', 'abc']], { stateUrl: '/state/p1' }, state);

        expect(fresh.error).toBe('No manifest');
        expect(fresh.posted).toEqual([]);
        expect(known.posted[0]).toBe('GET /state/p1');
        expect(known.lines).toEqual(['p.001.moodle.volHere']);
    });

    it('says why a volume was refused', async () => {
        const { lines } = await choose([['p.001.moodle.vol', 'abc']], { stateUrl: '/state/p1' }, state, () => ({ status: 400, body: '{"error":"It is not whole."}' }));

        expect(lines).toEqual(['p.001.moodle.volIt is not whole.']);
    });
});

describe('the pages of a move from Moodle', () => {
    it('says why a backup was refused, and lets the person go on with the others', async () => {
        const messages = { waiting: 'Waiting', uploading: '{0}%', reading: 'Reading', added: 'Added', failed: 'Failed', interrupted: 'Interrupted', tooLarge: 'Too large' };
        const window = await open(`<form action="/upload" data-moodle-upload data-config='${JSON.stringify({ maxFileSize: 10, maxChunkSize: 100, messages })}'>
            <input type="hidden" name="sourceId"><input type="file" name="file" multiple><button type="submit">Upload</button>
            <ul data-moodle-upload-files></ul><a class="d-none" data-moodle-upload-continue>Continue</a></form>`);
        const document = window.document;
        const answers = [{ status: 200, body: '{"sourceId":"s1","url":"/move/s1"}' }, { status: 400, body: '{"error":"It is of another site."}' }];
        const sent = fakeRequests(window, number => answers[number - 1]);
        window.eval(uploadScript);
        window.eval(moveScript);
        const input = document.querySelector('input[type="file"]');
        Object.defineProperty(input, 'files', { value: [new window.File(['a'], 'a.mbz'), new window.File(['b'], '<b>.mbz'), new window.File(['12345678901'], 'c.mbz')] });

        document.querySelector('form').dispatchEvent(new window.Event('submit', { cancelable: true }));
        await settle();

        expect([...document.querySelectorAll('li')].map(line => line.textContent)).toEqual(['a.mbzAdded', '<b>.mbzIt is of another site.', 'c.mbzToo large']);
        expect(sent).toHaveLength(2);
        expect(document.querySelector('[data-moodle-upload-continue]').getAttribute('href')).toBe('/move/s1');
        expect(document.querySelector('[data-moodle-upload-continue]').classList.contains('d-none')).toBe(false);
        expect(document.querySelector('button').disabled).toBe(false);
    });

    it('asks for a confirmation when an answer needs one, each time', async () => {
        const window = await open(`<div data-moodle-question><select><option value="a">A</option><option value="b" data-warning="Careful">B</option></select>
            <div class="d-none" data-moodle-warning><p data-moodle-warning-text></p><input type="checkbox" checked></div></div>`);
        window.eval(moveScript);
        const select = window.document.querySelector('select');
        const warning = window.document.querySelector('[data-moodle-warning]');

        select.value = 'b';
        select.dispatchEvent(new window.Event('change'));
        expect(warning.classList.contains('d-none')).toBe(false);
        expect(warning.textContent).toContain('Careful');
        expect(warning.querySelector('input').checked).toBe(false);

        select.value = 'a';
        select.dispatchEvent(new window.Event('change'));
        expect(warning.classList.contains('d-none')).toBe(true);
    });

    const todos = `<p data-moodle-todo-progress data-template="{0} of {1} done"></p><form action="/done" data-moodle-todos data-failed="Not saved"><div data-moodle-todo-error class="d-none"></div>
        <div><div class="form-check"><input type="checkbox" data-moodle-todo value="k1"></div></div><div><div class="form-check"><input type="checkbox" data-moodle-todo value="k2" checked></div><span data-moodle-todo-by>Done</span></div></form>`;

    it.each([
        ['saved', { ok: true, redirected: false }, true, '2 of 2 done', ''],
        ['refused', { ok: false, redirected: false }, false, '1 of 2 done', 'Not saved'],
        ['answered by a sign-in page', { ok: true, redirected: true }, false, '1 of 2 done', 'Not saved'],
    ])('keeps a mark only when it was %s', async (_, response, checked, progress, error) => {
        const window = await open(todos);
        const posted = [];
        window.fetch = (url, { body }) => {
            posted.push(Object.fromEntries(body));

            return Promise.resolve(response);
        };
        window.eval(moveScript);
        const box = window.document.querySelector('[value="k1"]');

        box.checked = true;
        box.dispatchEvent(new window.Event('change'));
        await settle();

        expect(posted).toEqual([{ key: 'k1', isDone: 'true' }]);
        expect(box.checked).toBe(checked);
        expect(box.disabled).toBe(false);
        expect(window.document.querySelector('[data-moodle-todo-progress]').textContent).toBe(progress);
        expect(window.document.querySelector('[data-moodle-todo-error]').textContent).toBe(error);
    });
});
