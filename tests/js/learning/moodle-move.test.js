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
