// Shows the fields of the kind of consent that is chosen: one the person gave, or one that follows from something else.
(function () {
    const kind = document.querySelector('[data-consent-kind]');

    if (!kind) {
        return;
    }

    const show = () => {
        const implied = kind.value === 'Implied';

        document.querySelectorAll('[data-consent-implied]').forEach(row => { row.hidden = !implied; });
        document.querySelectorAll('[data-consent-given]').forEach(row => { row.hidden = implied; });
    };

    kind.addEventListener('change', show);
    show();
}());
