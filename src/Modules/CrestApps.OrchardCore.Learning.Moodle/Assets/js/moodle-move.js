// The pages of a move from Moodle: uploads course backups one after another, reads again how far a run is, asks for a
// confirmation when an answer needs one, and keeps what was finished by hand.
(function () {
    'use strict';

    const pollDelay = 3000;
    const format = (template, value) => template.replace('{0}', value);

    function readConfig(form) {
        try {
            return JSON.parse(form.dataset.config) || {};
        } catch {
            return {};
        }
    }

    function messageOf(xhr, messages) {
        try {
            const response = JSON.parse(xhr.responseText);

            if (response.error) {
                return response.error;
            }
        } catch { /* not JSON: a message of the page stands in */ }

        if (xhr.status === 413) {
            return messages.tooLarge;
        }

        return xhr.status === 0 ? messages.interrupted : messages.failed;
    }

    function addLine(list, name) {
        const line = document.createElement('li');
        const title = document.createElement('span');
        const state = document.createElement('span');
        line.className = 'd-flex flex-wrap gap-2 py-1 border-bottom';
        title.className = 'me-auto text-break';
        title.textContent = name;
        line.append(title, state);
        list.append(line);

        return (text, kind) => {
            state.textContent = text;
            state.className = kind ? 'text-' + kind : 'text-body-secondary';
        };
    }

    function initializeUpload(form) {
        const config = readConfig(form);
        const messages = config.messages || {};
        const input = form.querySelector('input[type="file"]');
        const source = form.querySelector('input[name="sourceId"]');
        const list = form.querySelector('[data-moodle-upload-files]');
        const button = form.querySelector('button[type="submit"]');
        const next = form.querySelector('[data-moodle-upload-continue]');

        function sendOne(file, say) {
            return new Promise(resolve => {
                if (config.maxFileSize > 0 && file.size > config.maxFileSize) {
                    say(messages.tooLarge, 'danger');
                    resolve(null);

                    return;
                }

                window.chunkedUpload.send({
                    form,
                    file,
                    fieldName: input.name,
                    url: form.action,
                    maxChunkSize: config.maxChunkSize,
                    onProgress: percent => say(percent < 100 ? format(messages.uploading, percent) : messages.reading),
                    onSuccess: response => {
                        say(messages.added, 'success');
                        source.value = response.sourceId;
                        resolve(response.url);
                    },
                    onError: xhr => {
                        say(messageOf(xhr, messages), 'danger');
                        resolve(null);
                    },
                });
            });
        }

        form.addEventListener('submit', async event => {
            event.preventDefault();

            const files = [...input.files];

            if (!files.length) {
                return;
            }

            list.replaceChildren();
            next.classList.add('d-none');
            button.disabled = true;
            const lines = files.map(file => addLine(list, file.name));
            lines.forEach(say => say(messages.waiting));
            let url = null;
            let refused = 0;

            // One after another: the first backup makes the move the others are added to.
            for (let i = 0; i < files.length; i++) {
                const added = await sendOne(files[i], lines[i]);
                url = added || url;
                refused += added ? 0 : 1;
            }

            button.disabled = false;
            form.reset();

            if (url && !refused) {
                window.location.assign(url);
            } else if (url) {
                // The person reads first why a file was refused.
                next.href = url;
                next.classList.remove('d-none');
                next.focus();
            }
        });
    }

    // A package is its manifest and its volumes. The manifest goes first, as the site says then which volumes it waits for.
    function initializePackageUpload(form) {
        const config = readConfig(form);
        const messages = config.messages || {};
        const input = form.querySelector('input[type="file"]');
        const list = form.querySelector('[data-moodle-upload-files]');
        const error = form.querySelector('[data-moodle-upload-error]');
        const button = form.querySelector('button[type="submit"]');
        const next = form.querySelector('[data-moodle-upload-continue]');
        const isManifest = file => file.name.toLowerCase().endsWith('.json');
        const warn = event => event.preventDefault();

        function tell(text) {
            error.textContent = text || '';
            error.classList.toggle('d-none', !text);
        }

        async function readAnswer(response) {
            const answer = response.redirected ? null : await response.json().catch(() => null);

            if (!response.ok || !answer) {
                throw new Error(answer?.error || messages.failed);
            }

            return answer;
        }

        const readState = async url => readAnswer(await fetch(url, { headers: { 'X-Requested-With': 'XMLHttpRequest' } }));

        async function sendManifest(file) {
            const body = new FormData(form);
            body.set(input.name, file, file.name);

            return readAnswer(await fetch(form.action, { method: 'POST', body }));
        }

        const find = (state, file) => state.volumes.find(volume => volume.name === file.name);

        function sendVolume(state, file, say) {
            return new Promise(resolve => {
                window.chunkedUpload.send({
                    form,
                    file,
                    fieldName: input.name,
                    url: state.uploadUrl,
                    maxChunkSize: config.maxChunkSize,
                    uploadId: find(state, file).uploadId,
                    received: async () => find(await readState(state.stateUrl), file).received,
                    onProgress: percent => say(percent < 100 ? format(messages.uploading, percent) : messages.checking),
                    onInterrupted: () => say(messages.interrupted, 'warning'),
                    onSuccess: () => {
                        say(messages.added, 'success');
                        resolve();
                    },
                    onError: async xhr => {
                        // Another window may have finished it meanwhile.
                        const isStored = await readState(state.stateUrl).then(now => find(now, file).isStored, () => false);

                        say(isStored ? messages.added : messageOf(xhr, messages), isStored ? 'success' : 'danger');
                        resolve();
                    },
                });
            });
        }

        async function upload(files) {
            const manifests = files.filter(isManifest);
            const volumes = files.filter(file => !isManifest(file));

            if (manifests.length > 1) {
                throw new Error(messages.oneManifest);
            }

            if (!manifests.length && !config.stateUrl) {
                throw new Error(messages.noManifest);
            }

            let state = manifests.length ? await sendManifest(manifests[0]) : await readState(config.stateUrl);
            const lines = volumes.map(file => addLine(list, file.name));
            lines.forEach(say => say(messages.waiting));

            for (const [index, file] of volumes.entries()) {
                const volume = find(state, file);

                if (!volume) {
                    lines[index](messages.otherPackage, 'danger');
                } else if (volume.isStored) {
                    lines[index](messages.added, 'success');
                } else if (config.maxFileSize > 0 && file.size > config.maxFileSize) {
                    lines[index](messages.tooLarge, 'danger');
                } else {
                    await sendVolume(state, file, lines[index]);
                }
            }

            state = await readState(state.stateUrl);
            const missing = state.volumes.filter(volume => !volume.isStored).length;

            if (!missing) {
                window.removeEventListener('beforeunload', warn);
                window.location.assign(state.url);

                return;
            }

            // The person reads first what was refused, and what is still to come.
            tell(format(messages.missing, missing).replace('{1}', state.volumes.length));
            next.href = state.url;
            next.classList.remove('d-none');
            next.focus();
        }

        form.addEventListener('submit', async event => {
            event.preventDefault();

            const files = [...input.files];

            if (!files.length) {
                return;
            }

            list.replaceChildren();
            next.classList.add('d-none');
            tell('');
            button.disabled = true;
            window.addEventListener('beforeunload', warn);

            try {
                await upload(files);
            } catch (exception) {
                tell(exception instanceof TypeError ? messages.failed : exception.message);
            }

            window.removeEventListener('beforeunload', warn);
            button.disabled = false;
        });
    }

    function initializeRun(container) {
        const url = container.dataset.moodleRun;

        if (!url) {
            return;
        }

        const stateOf = root => root.querySelector('[data-moodle-run-state]')?.dataset.moodleRunState;
        const first = stateOf(container);

        async function read() {
            try {
                const response = await fetch(url, { headers: { 'X-Requested-With': 'XMLHttpRequest' } });

                if (response.ok && !response.redirected) {
                    const part = document.createElement('div');
                    part.innerHTML = await response.text();
                    const state = stateOf(part);

                    if (state && state !== first && !(first === 'Waiting' && state === 'Running')) {
                        // The buttons of the page change with the state of the run.
                        window.location.reload();

                        return;
                    }

                    if (state) {
                        container.replaceChildren(...part.childNodes);
                    }
                }
            } catch { /* the next turn tries again */ }

            window.setTimeout(read, pollDelay);
        }

        window.setTimeout(read, pollDelay);
    }

    function initializeQuestion(question) {
        const select = question.querySelector('select');
        const warning = question.querySelector('[data-moodle-warning]');

        if (!select || !warning) {
            return;
        }

        select.addEventListener('change', () => {
            const text = select.selectedOptions[0]?.dataset.warning;
            warning.classList.toggle('d-none', !text);
            warning.querySelector('[data-moodle-warning-text]').textContent = text || '';
            warning.querySelector('input[type="checkbox"]').checked = false;
        });
    }

    // A mark is saved as soon as it is set. When that fails it goes back, so the page never says what the site doesn't know.
    function initializeTodos(form) {
        const error = form.querySelector('[data-moodle-todo-error]');
        const progress = document.querySelector('[data-moodle-todo-progress]');
        const boxes = [...form.querySelectorAll('[data-moodle-todo]')];

        function count() {
            if (progress) {
                progress.textContent = format(progress.dataset.template, boxes.filter(box => box.checked).length).replace('{1}', boxes.length);
            }
        }

        async function save(box) {
            const body = new FormData(form);
            body.set('key', box.value);
            body.set('isDone', box.checked);
            box.disabled = true;
            let saved = false;

            try {
                const response = await fetch(form.action, { method: 'POST', body });
                saved = response.ok && !response.redirected;
            } catch { /* the message below says so */ }

            box.disabled = false;
            box.checked = saved ? box.checked : !box.checked;
            error.textContent = saved ? '' : form.dataset.failed;
            error.classList.toggle('d-none', saved);

            if (saved) {
                // Who did it and when is on the page the next time it is opened.
                box.closest('.form-check').parentElement.querySelector('[data-moodle-todo-by]')?.remove();
            }

            count();
        }

        boxes.forEach(box => box.addEventListener('change', () => save(box)));
    }

    function initialize() {
        document.querySelectorAll('[data-moodle-upload]').forEach(initializeUpload);
        document.querySelectorAll('[data-moodle-package-upload]').forEach(initializePackageUpload);
        document.querySelectorAll('[data-moodle-run]').forEach(initializeRun);
        document.querySelectorAll('[data-moodle-question]').forEach(initializeQuestion);
        document.querySelectorAll('[data-moodle-todos]').forEach(initializeTodos);
        document.querySelectorAll('[data-moodle-filter]').forEach(select => select.addEventListener('change', () => select.form.submit()));
        document.querySelectorAll('[data-moodle-print]').forEach(button => button.addEventListener('click', () => window.print()));
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initialize, { once: true });
    } else {
        initialize();
    }
})();
