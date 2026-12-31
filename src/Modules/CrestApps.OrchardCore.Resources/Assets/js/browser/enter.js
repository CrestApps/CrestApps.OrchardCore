const pressable = ['submit', 'button', 'reset', 'image'];

// Presses a button and returns whether its form is on its way to the site: a script or an invalid field can stop it.
function submits(button) {
    let submit = null;
    const remember = event => {
        submit = event;
    };

    button.form?.addEventListener('submit', remember, { capture: true, once: true });
    button.click();
    button.form?.removeEventListener('submit', remember, { capture: true });

    return submit !== null && !submit.defaultPrevented;
}

// Enter in a field presses the first submit button of the field's form, which is one for the whole page ("Pay now",
// "Save"). A box inside that form with a submit button of its own, such as a promotion code with "Apply", carries
// data-enter-box: Enter in its field presses the box's button instead, so it does exactly what a click on it does, once.
export function bindEnterBoxes(root) {
    let isLeaving = false;
    let timer = null;

    const startOver = () => {
        clearTimeout(timer);
        isLeaving = false;
    };

    // The browser doesn't say when somebody stops loading the answer. What is typed after that is new, and the same code can
    // be sent again after a few seconds. A page the browser brings back (the Back button) starts over too.
    root.addEventListener('input', startOver);
    root.defaultView?.addEventListener('pageshow', event => {
        if (event.persisted) {
            startOver();
        }
    });

    root.addEventListener('keydown', event => {
        // The Enter that accepts a word of an input method (keyCode 229 in Safari) isn't meant for the form.
        if (event.key !== 'Enter' || event.isComposing || event.keyCode === 229 || event.defaultPrevented) {
            return;
        }

        const field = event.target;

        if (!field || field.tagName !== 'INPUT' || pressable.includes(field.type)) {
            return;
        }

        const box = field.closest('[data-enter-box]');

        if (!box) {
            return;
        }

        // Whatever happens next, the form's first button is not the one that was meant.
        event.preventDefault();

        const button = box.querySelector('button[type="submit"], input[type="submit"], button:not([type])');

        // A held key repeats, and a second press comes before the site has answered the first.
        if (button && !event.repeat && !isLeaving) {
            isLeaving = submits(button);
            timer = setTimeout(startOver, 5000);
        }
    });
}
