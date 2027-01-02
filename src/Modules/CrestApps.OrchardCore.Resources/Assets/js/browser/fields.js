// Shows the elements that belong to the option chosen in a <select>, and hides the others:
//
//   <select id="kind" data-shows>...</select>
//   <div data-shown-by="kind" data-shown-for="Customer Item">...</div>
//
// data-shown-for lists the values of the options, separated by spaces. Hidden fields are still posted.
export function bindShownFields(root) {
    const show = select => root.querySelectorAll('[data-shown-by]').forEach(element => {
        if (element.dataset.shownBy === select.id) {
            element.hidden = !(element.dataset.shownFor || '').split(' ').includes(select.value);
        }
    });

    root.querySelectorAll('select[data-shows]').forEach(show);
    root.addEventListener('change', event => {
        if (event.target.matches?.('select[data-shows]')) {
            show(event.target);
        }
    });
}

// Makes the fields of an element part of a form they are not in, such as those of a sidebar beside the page's form:
//
//   <div data-fields-of="ticket-save">...</div>
//
// A field a picker adds after the page loaded joins the form when it is sent. A field of another form stays there.
export function bindOutsideFields(root) {
    const join = form => root.querySelectorAll('[data-fields-of] [name]').forEach(field => {
        if (field.closest('[data-fields-of]').dataset.fieldsOf === form.id && 'form' in field && !field.form) {
            field.setAttribute('form', form.id);
        }
    });

    root.querySelectorAll('[data-fields-of]').forEach(element => {
        const form = root.getElementById(element.dataset.fieldsOf);

        if (form) {
            join(form);
        }
    });
    root.addEventListener('submit', event => join(event.target), { capture: true });
}

// Fills a technical name from a title as the person types it, with the technical-name-generator script:
//
//   <input id="Name" data-technical-name-of="Title" />
export function bindTechnicalNames(root) {
    const page = root.defaultView;

    root.querySelectorAll('[data-technical-name-of]').forEach(field => {
        page?.initAutoGenerateTechnicalName?.(field.dataset.technicalNameOf, field.id);
    });
}
