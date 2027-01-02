// Adds and removes the rows of a repeating form section (a list of things on an edit page) without a client
// framework. The markup contract, documented in the Resources README:
//
//   [data-repeater]                      the section; bound once, however many views include the script
//     [data-repeater-rows]               where the rows live (a tbody or any element)
//       [data-repeater-row]              one row; it carries the hidden "<prefix>.Index" field holding its key
//         [data-repeater-remove]         removes its row
//         [data-repeater-title-source]   optional select whose chosen option names the row
//         [data-repeater-title]          optional element showing that name (data-repeater-title-empty when none)
//     template[data-repeater-template]   one blank row, with __KEY__ where the row's key goes
//     [data-repeater-add]                adds a row from the template and focuses its first field
//     [data-repeater-table]              optional, shown only while there are rows
//     [data-repeater-empty]              optional, shown only while there are none
//     data-repeater-max="5"              optional, on the section: the Add button is hidden while it has that many rows
//
// Rows bind through ASP.NET Core's ".Index" hidden-field convention, so a new row only needs a key no other row has
// and removed rows leave no gap the model binder trips over. A repeater nested in a row of another one is its own.
// Its template, written inside the outer one, carries __NESTED_KEY__ instead: adding the outer row gives __KEY__ that
// row's key, and hands the nested repeater __KEY__ for its own rows.
// A template's markup is inert, so the pickers of a new row (Orchard Core's "selectpicker" selects and this module's
// item selectors) start when it is added. Then, and after a row is removed, the section raises
// "crestapps:repeater-added" or "crestapps:repeater-removed" with the row in event.detail.row, so a page can set up
// anything else of a new row.
(function () {
    'use strict';

    const keyToken = '__KEY__';
    const nestedKeyToken = '__NESTED_KEY__';
    const boundAttribute = 'data-repeater-bound';
    const focusableSelector = 'input:not([type=hidden]):not([disabled]), select:not([disabled]), textarea:not([disabled])';

    let counter = 0;

    // The elements of a repeater that belong to it rather than to a repeater nested in one of its rows.
    const own = (container, selector) => Array.from(container.querySelectorAll(selector))
        .filter((element) => element.parentElement && element.parentElement.closest('[data-repeater]') === container);

    const ownFirst = (container, selector) => own(container, selector)[0] || null;

    const newKey = () => 'n' + Date.now().toString(36) + (counter++).toString(36);

    const refresh = (container) => {
        const rows = ownFirst(container, '[data-repeater-rows]');
        const count = rows ? own(container, '[data-repeater-row]').length : 0;
        const hasRows = count > 0;
        const max = parseInt(container.getAttribute('data-repeater-max') || '', 10);

        if (!Number.isNaN(max)) {
            own(container, '[data-repeater-add]').forEach((button) => {
                button.hidden = count >= max;
            });
        }

        own(container, '[data-repeater-table]').forEach((table) => {
            table.hidden = !hasRows;
        });

        own(container, '[data-repeater-empty]').forEach((empty) => {
            empty.hidden = hasRows;
        });
    };

    const raise = (container, name, row) => {
        container.dispatchEvent(new CustomEvent(name, { bubbles: true, detail: { row } }));
    };

    // Pages without pickers don't load the scripts these need.
    const startPickers = (row) => {
        if (window.CrestAppsItemSelector) {
            window.CrestAppsItemSelector.initAll(row);
        }

        if (window.Selectpicker) {
            row.querySelectorAll('select.selectpicker:not([data-item-selector])').forEach((select) => {
                window.Selectpicker.getOrCreateInstance(select);
            });
        }
    };

    // Gives the repeaters nested in a new row their own key token, and binds them.
    const startNested = (row) => {
        row.querySelectorAll('template[data-repeater-template]').forEach((template) => {
            template.innerHTML = template.innerHTML.split(nestedKeyToken).join(keyToken);
        });

        init(row);
    };

    const add = (container) => {
        const rows = ownFirst(container, '[data-repeater-rows]');
        const template = ownFirst(container, 'template[data-repeater-template]');

        if (!rows || !template) {
            return null;
        }

        const holder = document.createElement(rows.tagName === 'TBODY' ? 'tbody' : 'div');
        const added = [];

        holder.innerHTML = template.innerHTML.split(keyToken).join(newKey());

        while (holder.firstElementChild) {
            added.push(rows.appendChild(holder.firstElementChild));
        }

        refresh(container);

        const row = added[0] || null;

        if (row) {
            const first = row.querySelector(focusableSelector);

            if (first) {
                first.focus();
            }

            added.forEach(startPickers);
            added.forEach(startNested);
            raise(container, 'crestapps:repeater-added', row);
        }

        return row;
    };

    const remove = (container, row) => {
        row.remove();
        refresh(container);

        const addButton = ownFirst(container, '[data-repeater-add]');

        if (addButton && !addButton.hidden) {
            addButton.focus();
        }

        raise(container, 'crestapps:repeater-removed', row);
    };

    const updateTitle = (source) => {
        const row = source.closest('[data-repeater-row]');
        const title = row ? row.querySelector('[data-repeater-title]') : null;

        if (!title) {
            return;
        }

        const option = source.selectedIndex >= 0 ? source.options[source.selectedIndex] : null;

        title.textContent = option && option.value
            ? option.text
            : (title.getAttribute('data-repeater-title-empty') || '');
    };

    const owns = (container, element) => !!element && element.closest('[data-repeater]') === container;

    const bind = (container) => {
        if (container.hasAttribute(boundAttribute)) {
            return;
        }

        container.setAttribute(boundAttribute, '');

        container.addEventListener('click', (event) => {
            const addButton = event.target.closest('[data-repeater-add]');

            if (addButton && owns(container, addButton)) {
                event.preventDefault();
                add(container);

                return;
            }

            const removeButton = event.target.closest('[data-repeater-remove]');

            if (!removeButton) {
                return;
            }

            const row = removeButton.closest('[data-repeater-row]');

            // The button must remove a row of this repeater, not of one nested in it (that one handles its own).
            if (row && row.parentElement && owns(container, row.parentElement)) {
                event.preventDefault();
                remove(container, row);
            }
        });

        container.addEventListener('change', (event) => {
            const source = event.target.closest('[data-repeater-title-source]');

            if (source && owns(container, source.closest('[data-repeater-row]')?.parentElement)) {
                updateTitle(source);
            }
        });

        refresh(container);
    };

    // Binds every repeater in root (the document by default), such as the content a page loads later.
    const init = (root) => {
        const scope = root || document;

        if (scope.matches && scope.matches('[data-repeater]')) {
            bind(scope);
        }

        scope.querySelectorAll('[data-repeater]').forEach(bind);
    };

    window.crestAppsRepeater = { init, add, refresh };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', () => init(), { once: true });
    } else {
        init();
    }
})();
