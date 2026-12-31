// @ts-check

/**
 * @typedef {{ kind: 'question' | 'page', id: string }} PanelItem
 */

// What the page itself changes in a form: the draft version and the antiforgery token by a save, and the names of the number
// and date fields, which `invariant-number-inputs` adds to a form read after its script has run.
const ownFields = new Set(['draftVersion', '__RequestVerificationToken', '__Invariant']);

/**
 * Reads a form as text to tell whether its author changed it.
 * @param {HTMLFormElement} form the form
 * @returns {string} the values of its fields, without those the page itself changes
 */
export function formValues(form) {
    /** @type {string[]} */
    const values = [];

    new FormData(form).forEach((value, key) => {
        if (!ownFields.has(key)) {
            values.push(`${key}=${typeof value === 'string' ? value : value.name}`);
        }
    });

    return values.join('&');
}

/**
 * Works out whether a delete in the outline closes the editor panel: only when the delete went through and the item
 * open in the panel is gone from the new outline (deleted, or on the page that was deleted). Unsaved edits of any other
 * item stay in the panel.
 * @param {boolean} succeeded whether the server applied the delete
 * @param {PanelItem | null} open the item open in the panel, or null
 * @param {(kind: 'question' | 'page', id: string) => boolean} inOutline whether the new outline still has an item
 * @returns {boolean} whether to close the panel
 */
export function shouldClosePanel(succeeded, open, inOutline) {
    return succeeded && !!open?.id && !inOutline(open.kind, open.id);
}
