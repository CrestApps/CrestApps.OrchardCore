/*
 * A tax form's fields: a list for each level, whose rows are edited in a dialog that checks the formula on the server.
 * The page writes the texts shown here as JSON in data-tax-form-texts.
 */
(() => {
    const card = document.querySelector('[data-tax-form-fields]');
    const modalElement = document.getElementById('taxFormFieldModal');

    if (!card || !modalElement) {
        return;
    }

    // A modal is a child of the body, outside the card and the form it was rendered in.
    document.body.append(modalElement);

    const form = card.closest('form');
    const modal = window.bootstrap.Modal.getOrCreateInstance(modalElement);
    const input = name => modalElement.querySelector(`[data-field-input="${name}"]`);
    const result = modalElement.querySelector('[data-formula-result]');
    const texts = JSON.parse(document.querySelector('[data-tax-form-texts]').textContent);
    let editing = null;
    let isNew = false;
    let timer = null;

    const value = (row, name) => row.querySelector(`[data-field-value="${name}"]`);
    const random = () => 'n' + Math.random().toString(36).slice(2, 10);

    const badge = text => {
        const span = document.createElement('span');
        span.className = 'badge ta-badge fw-normal me-1';
        span.textContent = text;
        return span;
    };

    // Shows a row's values in its cells.
    const show = row => {
        const level = value(row, 'Level').value;
        row.querySelector('[data-field-show="Number"]').textContent = value(row, 'Number').value;
        row.querySelector('[data-field-show="Label"]').textContent = value(row, 'Label').value;

        const formula = row.querySelector('[data-field-show="Formula"]');
        formula.textContent = value(row, 'Formula').value || (value(row, 'AcceptsReportedAmounts').value === 'true' ? texts.noFormula : '');
        formula.title = value(row, 'Formula').value;

        const options = row.querySelector('[data-field-show="Options"]');
        options.replaceChildren();

        if (level === 'Recipient' && value(row, 'AddToFiling').value === 'true') {
            options.append(badge(texts.addedUp));
        }

        if (value(row, 'AcceptsReportedAmounts').value === 'true') {
            options.append(badge(texts.reported));
        }

        if (level === 'Recipient' && value(row, 'Print').value === 'Always') {
            options.append(badge(texts.printed));
        } else if (level === 'Recipient' && value(row, 'Print').value === 'WhenNotZero') {
            options.append(badge(texts.printedNotZero));
        }

        if (level === 'Recipient' && value(row, 'IsText').value === 'true') {
            options.append(badge(texts.text));
        } else if (value(row, 'CanBeCorrected').value === 'true') {
            options.append(badge(texts.corrected));
        }
    };

    const refreshEmpty = () => {
        card.querySelectorAll('[data-field-list]').forEach(table => {
            const level = table.getAttribute('data-field-list');
            card.querySelector(`[data-field-empty="${level}"]`).hidden = table.tBodies[0].rows.length > 0;
        });
    };

    const toggleRecipientOnly = () => {
        const recipient = input('Level').value === 'Recipient';
        modalElement.querySelectorAll('[data-recipient-only]').forEach(element => element.hidden = !recipient);
        modalElement.querySelectorAll('[data-amount-only]').forEach(element => element.hidden = recipient && input('IsText').checked);
    };

    // Checks the formula on the server against the numbers the page has now.
    const check = () => {
        clearTimeout(timer);
        timer = setTimeout(async () => {
            const data = new FormData();
            data.append('__RequestVerificationToken', form.querySelector('input[name="__RequestVerificationToken"]').value);
            data.append('Source', card.getAttribute('data-source') || '');
            data.append('Number', input('Number').value);
            data.append('Level', input('Level').value);
            data.append('Formula', input('Formula').value);
            data.append('IsText', input('Level').value === 'Recipient' && input('IsText').checked);

            card.querySelectorAll('[data-field-row]').forEach(row => {
                // No formula reads a text.
                if (row === editing || (value(row, 'Level').value !== 'Filing' && value(row, 'IsText').value === 'true')) {
                    return;
                }

                const number = value(row, 'Number').value;

                if (value(row, 'Level').value === 'Filing') {
                    data.append('FilingNumbers', number);
                } else {
                    data.append('RecipientNumbers', number);

                    if (value(row, 'AddToFiling').value === 'true') {
                        data.append('TotaledNumbers', number);
                    }
                }
            });

            result.className = 'form-text';
            result.textContent = texts.checking;

            try {
                const response = await fetch(card.getAttribute('data-check-url'), { method: 'POST', body: data });
                const answer = await response.json();
                result.className = answer.ok ? 'form-text text-success' : 'form-text text-danger';
                result.textContent = (answer.ok ? '✓ ' : '✗ ') + answer.message;
            } catch {
                result.className = 'form-text text-warning';
                result.textContent = texts.failed;
            }
        }, 300);
    };

    const open = (row, created) => {
        editing = row;
        isNew = created;

        ['Number', 'Label', 'Level', 'Formula', 'Print'].forEach(name => input(name).value = value(row, name).value);
        ['AddToFiling', 'AcceptsReportedAmounts', 'IsText', 'CanBeCorrected', 'IsCount'].forEach(name => input(name).checked = value(row, name).value === 'true');

        toggleRecipientOnly();
        check();
        modal.show();
    };

    const add = level => {
        const template = card.querySelector('template[data-field-template]');
        const body = card.querySelector(`table[data-field-list="${level}"] tbody`);

        body.insertAdjacentHTML('beforeend', template.innerHTML.replaceAll('__index__', random()));

        const row = body.lastElementChild;
        value(row, 'Level').value = level;
        value(row, 'Print').value = level === 'Recipient' ? 'Always' : 'Never';
        value(row, 'AddToFiling').value = level === 'Recipient' ? 'true' : 'false';
        open(row, true);
    };

    modalElement.querySelector('[data-field-apply]').addEventListener('click', () => {
        if (!editing) {
            return;
        }

        ['Number', 'Label', 'Level', 'Formula', 'Print'].forEach(name => value(editing, name).value = input(name).value.trim());
        ['AddToFiling', 'AcceptsReportedAmounts', 'IsText', 'CanBeCorrected', 'IsCount'].forEach(name => value(editing, name).value = input(name).checked ? 'true' : 'false');

        // A field moved to the other level moves to its list.
        const level = value(editing, 'Level').value;
        const body = card.querySelector(`table[data-field-list="${level}"] tbody`);

        if (editing.parentElement !== body) {
            body.append(editing);
        }

        show(editing);
        isNew = false;
        modal.hide();
    });

    // A new field closed without Done is not added.
    modalElement.addEventListener('hidden.bs.modal', () => {
        if (isNew && editing) {
            editing.remove();
        }

        editing = null;
        isNew = false;
        refreshEmpty();
    });

    input('Level').addEventListener('change', () => {
        toggleRecipientOnly();
        check();
    });
    ['Number', 'Formula'].forEach(name => input(name).addEventListener('input', check));
    input('AddToFiling').addEventListener('change', check);
    input('IsText').addEventListener('change', () => {
        toggleRecipientOnly();
        check();
    });

    modalElement.querySelectorAll('[data-insert-function]').forEach(button => button.addEventListener('click', () => {
        const formula = input('Formula');
        const text = button.getAttribute('data-insert-function').split('(')[0] + '(';
        const start = formula.selectionStart ?? formula.value.length;
        const end = formula.selectionEnd ?? formula.value.length;

        formula.setRangeText(text, start, end, 'end');
        formula.focus();
        check();
    }));

    card.querySelectorAll('[data-add-field]').forEach(button => button.addEventListener('click', () => add(button.getAttribute('data-add-field'))));

    document.querySelectorAll('[data-add-row]').forEach(button => {
        button.addEventListener('click', () => {
            const kind = button.getAttribute('data-add-row');
            const template = document.querySelector(`template[data-row-template="${kind}"]`);
            const body = document.querySelector(`table[data-rows="${kind}"] tbody`);

            if (!template || !body) {
                return;
            }

            body.insertAdjacentHTML('beforeend', template.innerHTML.replaceAll('__index__', random()));
            body.lastElementChild?.querySelector('input:not([type=hidden])')?.focus();
        });
    });

    document.addEventListener('click', event => {
        const edit = event.target.closest('[data-field-edit]');

        if (edit) {
            open(edit.closest('tr'), false);

            return;
        }

        const remove = event.target.closest('[data-remove-row]');

        if (remove) {
            remove.closest('tr')?.remove();
            refreshEmpty();

            return;
        }

        const move = event.target.closest('[data-move]');

        if (move) {
            const row = move.closest('tr');

            if (move.getAttribute('data-move') === 'up' && row?.previousElementSibling) {
                row.parentElement.insertBefore(row, row.previousElementSibling);
            } else if (move.getAttribute('data-move') === 'down' && row?.nextElementSibling) {
                row.parentElement.insertBefore(row.nextElementSibling, row);
            }
        }
    });

    card.querySelectorAll('[data-field-row]').forEach(show);
    refreshEmpty();
})();
