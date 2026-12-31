// @ts-check
/*
 * Shows a field the browser refuses when it is in a part of the form that is closed. A browser checks a form before it
 * posts it, and stops at a value it refuses; when that field is in another tab or a closed panel, it can't put its message
 * anywhere, so the button seems to do nothing. The field's tab, panel or details opens first, and the browser then puts
 * the cursor in the field with its message.
 */

/**
 * Lists the closed parts a field is in, from the outermost to the innermost.
 * @param {Element} field The field.
 * @returns {{ kind: 'tab' | 'collapse' | 'details', element: Element }[]} The closed parts.
 */
export function closedParts(field) {
    /** @type {{ kind: 'tab' | 'collapse' | 'details', element: Element }[]} */
    const parts = [];

    for (let element = field.parentElement; element; element = element.parentElement) {
        if (element.classList.contains('tab-pane') && !element.classList.contains('active')) {
            parts.unshift({ kind: 'tab', element });
        } else if (element.classList.contains('collapse') && !element.classList.contains('show')) {
            parts.unshift({ kind: 'collapse', element });
        } else if (element.tagName === 'DETAILS' && !element.hasAttribute('open')) {
            parts.unshift({ kind: 'details', element });
        }
    }

    return parts;
}

/**
 * Opens the closed parts a field is in.
 * @param {Element} field The field.
 * @returns {boolean} Whether any was closed.
 */
export function reveal(field) {
    const bootstrap = /** @type {any} */ (globalThis).bootstrap;
    const parts = closedParts(field);

    for (const { kind, element } of parts) {
        if (kind === 'details') {
            element.setAttribute('open', '');
        } else if (kind === 'collapse') {
            bootstrap?.Collapse.getOrCreateInstance(element, { toggle: false }).show();
        } else {
            const id = CSS.escape(element.id);
            const tab = element.id ? document.querySelector(`[data-bs-toggle="tab"][data-bs-target="#${id}"], [data-bs-toggle="tab"][href="#${id}"], [data-bs-toggle="pill"][data-bs-target="#${id}"], [data-bs-toggle="pill"][href="#${id}"]`) : null;

            if (tab) {
                bootstrap?.Tab.getOrCreateInstance(tab).show();
            }
        }
    }

    return parts.length > 0;
}

/**
 * Watches the forms of a page.
 * @param {Document} doc The page.
 */
export function watchForms(doc) {
    let answered = false;

    // The event doesn't bubble, and a form raises one for each field it refuses: the first is the one the browser shows.
    doc.addEventListener('invalid', event => {
        if (answered) {
            return;
        }

        answered = true;

        const field = /** @type {HTMLInputElement} */ (event.target);

        if (!reveal(field)) {
            setTimeout(() => {
                answered = false;
            });

            return;
        }

        // A panel that opens with a movement is not there yet when the browser looks for the field.
        setTimeout(() => {
            if (doc.activeElement !== field) {
                field.focus({ preventScroll: true });
                field.reportValidity();
            }

            // The browser scrolls only as far as the edge of the window, where a sticky bar of buttons covers the field.
            field.scrollIntoView({ block: 'center', behavior: 'instant' });

            answered = false;
        }, 400);
    }, true);
}

if (typeof document !== 'undefined') {
    watchForms(document);
}
