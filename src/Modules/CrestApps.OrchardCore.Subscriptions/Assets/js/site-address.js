// @ts-check
/*
 * The new-site step of a store whose sites are child tenants.
 *
 * The address of the site follows its name until the buyer types an address of their own. The server makes the same suggestion
 * when the field is left empty, so the step works without this script.
 */

const MAX_LENGTH = 40;

/**
 * Turns the name of a site into the first part of an address.
 * @param {string} name The name.
 * @returns {string} Lowercase letters, digits and single hyphens.
 */
function suggestAddress(name) {
    return name
        .normalize('NFD')
        .replace(/[\u0300-\u036f]/g, '')
        .toLowerCase()
        .replace(/[^a-z0-9]+/g, '-')
        .replace(/^-+|-+$/g, '')
        .slice(0, MAX_LENGTH)
        .replace(/-+$/, '');
}

/**
 * Keeps the address in step with the name.
 * @param {ParentNode} root Where the two fields are.
 */
function followName(root) {
    const name = /** @type {HTMLInputElement | null} */ (root.querySelector('[data-site-name]'));
    const address = /** @type {HTMLInputElement | null} */ (root.querySelector('[data-site-address]'));

    if (!name || !address) {
        return;
    }

    let isOwn = address.value.length > 0;

    address.addEventListener('input', () => {
        isOwn = address.value.length > 0;
    });

    name.addEventListener('input', () => {
        if (!isOwn) {
            address.value = suggestAddress(name.value);
        }
    });
}

followName(document);
