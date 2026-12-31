// @ts-check
/*
 * Tells apart the controls of repeated parts of the designer (branches, choices, endings, rules...). Every row of a list
 * has the same buttons and fields, so "Remove" or "Go to" alone says nothing to a screen reader, or to an assistant that
 * works by their names: each gets the name of its part in front, such as "Branch 2: Go to".
 */

/**
 * Puts the parts a control sits in before its own name.
 * @param {string[]} parts The parts, from the outermost to the innermost.
 * @param {string} label The control's own name.
 * @returns {string} The full name.
 */
export function fullLabel(parts, label) {
    return [...parts, label].filter(Boolean).join(': ');
}

/**
 * Names one item of a list.
 * @param {string} pattern The name with {0} for the item's number, such as "Branch {0}".
 * @param {number} index The item's position, from 0.
 * @returns {string} The name.
 */
export function itemLabel(pattern, index) {
    return pattern.replace('{0}', String(index + 1));
}

/**
 * Lists the named parts a control sits in, from the outermost to the innermost.
 * @param {Element} control The control.
 * @returns {string[]} The names.
 */
function partsOf(control) {
    /** @type {string[]} */
    const parts = [];

    for (let element = control.parentElement; element; element = element.parentElement) {
        if (element.hasAttribute('data-repeater-item')) {
            const list = element.parentElement;
            const pattern = /** @type {HTMLElement | null} */ (list?.closest('[data-repeater]') ?? null)?.dataset.partLabel;

            if (list && pattern) {
                parts.unshift(itemLabel(pattern, Array.from(list.children).filter(item => item.hasAttribute('data-repeater-item')).indexOf(element)));
            }
        } else if (element.dataset.partLabel && !element.hasAttribute('data-repeater')) {
            parts.unshift(element.dataset.partLabel);
        }
    }

    return parts;
}

/**
 * Names every control of the repeated parts under a root. It may run again after rows were added, moved or removed.
 * @param {ParentNode} root Where to look.
 */
export function labelParts(root) {
    root.querySelectorAll('[data-part-label] [aria-label], [data-part-label] button').forEach(node => {
        const control = /** @type {HTMLElement} */ (node);

        control.dataset.ownLabel ??= control.getAttribute('aria-label') ?? control.textContent?.trim() ?? '';

        const parts = partsOf(control);

        if (parts.length > 0 && control.dataset.ownLabel) {
            control.setAttribute('aria-label', fullLabel(parts, control.dataset.ownLabel));
        }
    });
}
