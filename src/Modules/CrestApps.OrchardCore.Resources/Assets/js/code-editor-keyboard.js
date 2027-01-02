// @ts-check
/*
 * Lets someone leave a code editor with the keyboard. Tab adds an indent in Orchard Core's code editor (Monaco), so without
 * a mouse there is no way on from it. After Esc, Tab and Shift+Tab move to the next and the previous field instead, until
 * something else is typed or the editor is left.
 *
 * It works for every editor of the page. An element with data-code-editor-hint, which says so, shows once there is one.
 */

/**
 * Watches the keys of an editor.
 * @param {any} editor The Monaco editor.
 * @param {any} monaco The Monaco API.
 */
export function watchEditor(editor, monaco) {
    let leaves = false;

    editor.onKeyDown((/** @type {any} */ event) => {
        if (event.keyCode === monaco.KeyCode.Escape) {
            leaves = true;
        } else if (event.keyCode === monaco.KeyCode.Tab) {
            // The editor doesn't get the key, so the browser moves the focus as it does from any field.
            if (leaves) {
                event.stopPropagation();
            }
        } else if (event.keyCode !== monaco.KeyCode.Shift) {
            leaves = false;
        }
    });

    editor.onDidBlurEditorWidget(() => { leaves = false; });
}

/**
 * Watches the editors a page has and the ones it adds.
 * @param {any} monaco The Monaco API.
 * @param {Document} doc The page.
 */
export function watchEditors(monaco, doc) {
    const watched = new WeakSet();

    /** @param {any} editor The editor. */
    const add = editor => {
        if (watched.has(editor)) {
            return;
        }

        watched.add(editor);
        watchEditor(editor, monaco);

        for (const hint of /** @type {NodeListOf<HTMLElement>} */ (doc.querySelectorAll('[data-code-editor-hint]'))) {
            hint.hidden = false;
        }
    };

    monaco.editor.onDidCreateEditor(add);
    monaco.editor.getEditors().forEach(add);
}

if (typeof document !== 'undefined') {
    document.addEventListener('DOMContentLoaded', () => {
        /** @type {any} */ (globalThis).__orchardCoreMonacoReady?.then((/** @type {any} */ monaco) => watchEditors(monaco, document));
    });
}
