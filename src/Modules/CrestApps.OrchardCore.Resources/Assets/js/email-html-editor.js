// The editor of an HTML e-mail body with Liquid: Orchard Core's code editor (Monaco, in its Liquid language, which also
// completes HTML), and a live preview of the e-mail. The owning module renders the preview, since only it knows the
// e-mail's Liquid values; the result is shown in a sandboxed frame, which runs no script and can't reach the page.
//
// The EmailHtmlEditor shape renders the markup: a container with data-email-html-editor, the form's own textarea, an
// empty code editor, and the preview pane. Without this script the textarea stays as it is and the preview is hidden.
(function () {
    'use strict';

    const initializedAttribute = 'data-email-html-editor-initialized';
    const splitMinWidth = 992;
    const refreshDelay = 400;

    const ready = (callback) => {
        if (document.readyState !== 'loading') {
            callback();

            return;
        }

        document.addEventListener('DOMContentLoaded', callback, { once: true });
    };

    const isDarkTheme = () => {
        const theme = document.documentElement.dataset.bsTheme;

        return theme === 'dark' || (theme === 'auto' && window.matchMedia('(prefers-color-scheme: dark)').matches);
    };

    // Monaco's theme is global, so one observer keeps every editor of the page in the admin theme's colors.
    let themeWatched = false;

    const watchTheme = (monaco) => {
        const apply = () => monaco.editor.setTheme(isDarkTheme() ? 'vs-dark' : 'vs');

        apply();

        if (themeWatched) {
            return;
        }

        themeWatched = true;
        new MutationObserver(apply).observe(document.documentElement, { attributes: true, attributeFilter: ['data-bs-theme'] });
    };

    // Orchard Core's Liquid completion is set up once per page, when its Liquid feature is on.
    let liquidConfigured = false;

    const configureLiquid = (monaco) => {
        if (liquidConfigured || typeof window.ConfigureLiquidIntellisense !== 'function') {
            return;
        }

        liquidConfigured = true;

        try {
            window.ConfigureLiquidIntellisense(monaco);
        } catch (error) {
            console.warn('The Liquid completion of the e-mail editor could not be set up.', error);
        }
    };

    const setPressed = (buttons, value, attribute) => {
        buttons.forEach((button) => {
            const pressed = button.getAttribute(attribute) === value;

            button.classList.toggle('active', pressed);
            button.setAttribute('aria-pressed', pressed ? 'true' : 'false');
        });
    };

    const initialize = (container) => {
        if (container.hasAttribute(initializedAttribute)) {
            return;
        }

        container.setAttribute(initializedAttribute, '');

        const textArea = container.querySelector('[data-email-html-editor-input]');

        if (!textArea) {
            return;
        }

        const form = textArea.form;
        const codeElement = container.querySelector('[data-email-html-editor-code]');
        const toolbar = container.querySelector('[data-email-html-editor-toolbar]');
        const viewButtons = Array.from(container.querySelectorAll('[data-email-html-editor-view]'));
        const widthButtons = Array.from(container.querySelectorAll('[data-email-html-editor-width]'));
        const previewPane = container.querySelector('[data-email-html-editor-preview]');
        const frame = container.querySelector('[data-email-html-editor-frame]');
        const subject = container.querySelector('[data-email-html-editor-subject]');
        const subjectRow = container.querySelector('[data-email-html-editor-subject-row]');
        const errorElement = container.querySelector('[data-email-html-editor-error]');
        const previewUrl = container.dataset.previewUrl;
        const fieldNames = (container.dataset.postFields || '').split(/\s+/).filter(Boolean);
        const hasPreview = Boolean(previewUrl && previewPane && frame);

        let request = null;
        let timer = null;
        let version = 0;

        // Shows the message, or the editor's own text when the answer gives none.
        const showError = (message) => {
            if (!errorElement) {
                return;
            }

            errorElement.textContent = message || container.dataset.errorText || '';
            errorElement.classList.toggle('d-none', !errorElement.textContent);
        };

        const hideError = () => {
            if (!errorElement) {
                return;
            }

            errorElement.textContent = '';
            errorElement.classList.add('d-none');
        };

        const fieldValue = (name) => {
            const field = form ? form.elements.namedItem(name) : null;

            return field && 'value' in field ? field.value : null;
        };

        const refresh = async () => {
            if (!hasPreview) {
                return;
            }

            const current = ++version;

            if (request) {
                request.abort();
            }

            request = new AbortController();

            const data = new FormData();

            data.append('body', textArea.value);
            fieldNames.forEach((name) => {
                const value = fieldValue(name);

                if (value !== null) {
                    data.append(name, value);
                }
            });

            const token = form ? form.querySelector('input[name="__RequestVerificationToken"]') : null;

            if (token) {
                data.append('__RequestVerificationToken', token.value);
            }

            try {
                const response = await fetch(previewUrl, {
                    method: 'POST',
                    body: data,
                    credentials: 'same-origin',
                    headers: { Accept: 'application/json' },
                    signal: request.signal,
                });

                // Only the answer to the latest change is shown.
                if (current !== version) {
                    return;
                }

                const result = await response.json().catch(() => null);

                if (!response.ok || !result) {
                    showError(result && Array.isArray(result.errors) ? result.errors.join(' ') : null);

                    return;
                }

                hideError();

                if (subject) {
                    subject.textContent = result.subject || '';
                }

                if (subjectRow) {
                    subjectRow.classList.toggle('d-none', !result.subject);
                }

                // Set as a property: the HTML is never parsed into this page, only into the sandboxed frame.
                frame.srcdoc = result.html || '';
            } catch (error) {
                if (error.name !== 'AbortError' && current === version) {
                    showError(null);
                }
            }
        };

        const schedule = () => {
            window.clearTimeout(timer);
            timer = window.setTimeout(refresh, refreshDelay);
        };

        const setView = (view) => {
            container.dataset.view = view;
            setPressed(viewButtons, view, 'data-email-html-editor-view');

            if (view !== 'code') {
                schedule();
            }
        };

        const setWidth = (width) => {
            container.dataset.previewWidth = width;
            setPressed(widthButtons, width, 'data-email-html-editor-width');
        };

        if (toolbar) {
            toolbar.classList.remove('d-none');
        }

        viewButtons.forEach((button) => button.addEventListener('click', () => setView(button.getAttribute('data-email-html-editor-view'))));
        widthButtons.forEach((button) => button.addEventListener('click', () => setWidth(button.getAttribute('data-email-html-editor-width'))));

        setWidth('desktop');
        setView(hasPreview && window.innerWidth >= splitMinWidth ? 'split' : 'code');

        if (hasPreview) {
            textArea.addEventListener('input', schedule);

            fieldNames.forEach((name) => {
                const field = form ? form.elements.namedItem(name) : null;

                if (field && typeof field.addEventListener === 'function') {
                    field.addEventListener('input', schedule);
                    field.addEventListener('change', schedule);
                }
            });

            refresh();
        }

        if (!codeElement || !window.__orchardCoreMonacoReady) {
            return;
        }

        window.__orchardCoreMonacoReady.then((monaco) => {
            configureLiquid(monaco);
            watchTheme(monaco);

            const editor = monaco.editor.create(codeElement, {
                value: textArea.value,
                language: 'liquid',
                automaticLayout: true,
                minimap: { enabled: false },
                scrollBeyondLastLine: false,
                wordWrap: 'on',
                readOnly: textArea.disabled || Boolean(textArea.closest('fieldset[disabled]')),
            });

            codeElement.classList.remove('d-none');
            textArea.classList.add('d-none');

            editor.onDidChangeModelContent(() => {
                textArea.value = editor.getValue();
                schedule();
            });

            if (form) {
                form.addEventListener('submit', () => {
                    textArea.value = editor.getValue();
                });
            }
        });
    };

    ready(() => document.querySelectorAll('[data-email-html-editor]').forEach(initialize));
})();
