// Sends one file of a form, in parts when it is larger than the site takes in one request. Each part goes with the other
// fields of the form, the id of the upload and a Content-Range header; the server puts the parts together and answers the
// last one as it would answer the whole file.
window.chunkedUpload = (function () {
    'use strict';

    const uploadIdFieldName = '__chunkedFileUploadId';
    const maximumTries = 10;
    const longestWait = 30000;

    // No answer, a server that is busy or restarting: the same request may work in a moment.
    const isPassing = xhr => xhr.status === 0 || xhr.status === 408 || xhr.status === 429 || xhr.status >= 500;
    const wait = milliseconds => new Promise(resolve => window.setTimeout(resolve, milliseconds));

    function post(options, file, prepare, onProgress, onSuccess) {
        const data = new FormData(options.form);
        const xhr = new XMLHttpRequest();

        data.set(options.fieldName, file, options.file.name);
        xhr.addEventListener('error', () => options.onError(xhr));
        xhr.addEventListener('load', () => {
            if (xhr.status < 200 || xhr.status >= 300) {
                options.onError(xhr);

                return;
            }

            let response;

            try {
                response = JSON.parse(xhr.responseText);
            } catch {
                // A sign-in page, such as after the session ended, is no answer.
                options.onError(xhr);

                return;
            }

            onSuccess(response);
        });
        xhr.upload.addEventListener('progress', event => {
            if (event.lengthComputable) {
                onProgress(event.loaded / event.total);
            }
        });
        xhr.open('POST', options.url);
        prepare(xhr, data);
        xhr.send(data);
    }

    // options: form, file, fieldName, url, maxChunkSize, onProgress(percent), onSuccess(response), onError(xhr).
    // An upload that goes on after a lost connection also has uploadId, the same one each time the file is sent, and
    // received(), which asks the server how many bytes of it have arrived. onInterrupted() is told before every new try.
    function send(options) {
        const size = options.file.size;
        const chunkSize = options.maxChunkSize > 0 ? options.maxChunkSize : size;
        const report = done => options.onProgress?.(Math.round(Math.min(done, 1) * 100));
        const resumes = typeof options.received === 'function';

        if (size <= chunkSize && !resumes) {
            post(options, options.file, () => {}, report, options.onSuccess);

            return;
        }

        const uploadId = options.uploadId || crypto.randomUUID();
        let tries = 0;

        function sendFrom(start) {
            const end = Math.min(start + chunkSize, size);

            post(
                { ...options, onError: resumes ? goOn : options.onError },
                options.file.slice(start, end, options.file.type),
                (xhr, data) => {
                    data.set(uploadIdFieldName, uploadId);
                    xhr.setRequestHeader('Content-Range', `bytes ${start}-${end - 1}/${size}`);
                },
                part => report((start + part * (end - start)) / size),
                response => {
                    tries = 0;

                    if (end < size) {
                        sendFrom(end);
                    } else {
                        options.onSuccess(response);
                    }
                });
        }

        // The last part is always sent, also when it arrived before, because its answer is the one of the whole file.
        const resume = async () => sendFrom(Math.max(0, Math.min(await options.received(), size - 1)));

        async function goOn(xhr) {
            while (isPassing(xhr) && tries < maximumTries) {
                options.onInterrupted?.();
                await wait(Math.min(1000 * 2 ** tries, longestWait));
                tries++;

                try {
                    await resume();

                    return;
                } catch { /* the server can't be asked yet either */ }
            }

            options.onError(xhr);
        }

        if (resumes) {
            resume().catch(() => goOn({ status: 0, responseText: '' }));
        } else {
            sendFrom(0);
        }
    }

    return { send };
})();
