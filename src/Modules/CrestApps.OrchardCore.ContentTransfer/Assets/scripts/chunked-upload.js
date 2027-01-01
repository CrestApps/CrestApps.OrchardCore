// Sends one file of a form, in parts when it is larger than the site takes in one request. Each part goes with the other
// fields of the form, the id of the upload and a Content-Range header; the server puts the parts together and answers the
// last one as it would answer the whole file.
window.chunkedUpload = (function () {
    'use strict';

    const uploadIdFieldName = '__chunkedFileUploadId';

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
    function send(options) {
        const size = options.file.size;
        const chunkSize = options.maxChunkSize > 0 ? options.maxChunkSize : size;
        const report = done => options.onProgress?.(Math.round(Math.min(done, 1) * 100));

        if (size <= chunkSize) {
            post(options, options.file, () => {}, report, options.onSuccess);

            return;
        }

        const uploadId = crypto.randomUUID();

        (function sendFrom(start) {
            const end = Math.min(start + chunkSize, size);

            post(
                options,
                options.file.slice(start, end, options.file.type),
                (xhr, data) => {
                    data.set(uploadIdFieldName, uploadId);
                    xhr.setRequestHeader('Content-Range', `bytes ${start}-${end - 1}/${size}`);
                },
                part => report((start + part * (end - start)) / size),
                response => end < size ? sendFrom(end) : options.onSuccess(response));
        })(0);
    }

    return { send };
})();
