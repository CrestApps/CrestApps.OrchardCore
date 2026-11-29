// @ts-check

/**
 * @typedef {{ kind: 'question' | 'page', id: string }} PanelItem
 */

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
