// The color scheme editor: keeps each color picker and its text field in step, and redraws the preview as the form
// changes. The server works the preview's colors out, with the same code that writes the site's stylesheet.
(() => {
    const previewDelay = 250;
    const hexPattern = /^#[0-9a-f]{6}$/i;

    const initialize = form => {
        const sheet = new CSSStyleSheet();
        let timer;
        let request;

        document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];

        const refresh = async () => {
            request?.abort();
            request = new AbortController();

            try {
                const response = await fetch(form.dataset.previewUrl, {
                    method: 'POST',
                    body: new FormData(form),
                    signal: request.signal,
                });

                // There is nothing to draw while a color is still being typed (204), and the last preview stays. A session that
                // ended is redirected to the login page, which is no stylesheet.
                if (response.status === 200 && !response.redirected) {
                    sheet.replaceSync(await response.text());
                }
            } catch (error) {
                if (error.name !== 'AbortError') {
                    console.error('The preview of the color scheme could not be loaded.', error);
                }
            }
        };

        const schedule = () => {
            clearTimeout(timer);
            timer = setTimeout(refresh, previewDelay);
        };

        form.addEventListener('input', event => {
            const field = event.target;

            if (field.dataset.schemeColorPicker) {
                document.getElementById(field.dataset.schemeColorPicker).value = field.value;
            } else if (field.dataset.schemeColorHex !== undefined && hexPattern.test(field.value.trim())) {
                form.querySelector(`[data-scheme-color-picker="${field.id}"]`).value = field.value.trim().toLowerCase();
            }

            schedule();
        });

        refresh();
    };

    document.querySelectorAll('[data-theme-scheme-editor]').forEach(initialize);
})();
