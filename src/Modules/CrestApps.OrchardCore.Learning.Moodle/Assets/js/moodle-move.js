// The pages of a move from Moodle: uploads course backups one after another, reads again how far a run is, and asks for a
// confirmation when an answer needs one.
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

    function initialize() {
        document.querySelectorAll('[data-moodle-upload]').forEach(initializeUpload);
        document.querySelectorAll('[data-moodle-run]').forEach(initializeRun);
        document.querySelectorAll('[data-moodle-question]').forEach(initializeQuestion);
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initialize, { once: true });
    } else {
        initialize();
    }
})();
