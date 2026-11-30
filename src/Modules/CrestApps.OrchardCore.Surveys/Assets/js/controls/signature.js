// Lets a respondent sign on a canvas with a finger, a pen or the mouse, and keeps the drawing as a PNG data URL in the
// question's hidden input.
import { notifyChange } from './survey-change.js';

/**
 * Works out the size of a canvas bitmap for the size the canvas shows at, so strokes land under the pointer.
 * @param {number} cssWidth the width the canvas shows at, in CSS pixels
 * @param {number} cssHeight the height the canvas shows at, in CSS pixels
 * @param {number} ratio the device pixel ratio
 * @returns {{ width: number, height: number } | null} the bitmap size, or null while the canvas is hidden
 */
export function bitmapSize(cssWidth, cssHeight, ratio) {
    if (!(cssWidth > 0) || !(cssHeight > 0)) {
        return null;
    }

    return { width: Math.round(cssWidth * ratio), height: Math.round(cssHeight * ratio) };
}

export function initSignatures(root) {
    for (const control of root.querySelectorAll('[data-survey-signature]')) {
        const canvas = control.querySelector('canvas');
        const input = control.querySelector('input[type="hidden"]');
        const clear = control.querySelector('[data-signature-clear]');

        // Initialized once, however often the page's controls are initialized.
        if (!canvas || !input || control.dataset.readonly === 'true' || control.dataset.surveyControlReady === 'true') {
            continue;
        }

        control.dataset.surveyControlReady = 'true';
        control.querySelector('[data-signature-pad]').hidden = false;

        const context = canvas.getContext('2d');
        let drawing = false;
        let drawn = false;

        // Puts the signature kept so far back on the canvas, scaled to its new size: resizing a canvas clears it.
        const redraw = () => {
            if (!input.value) {
                return;
            }

            const image = new Image();
            image.onload = () => context.drawImage(image, 0, 0, canvas.clientWidth, canvas.clientHeight);
            image.src = input.value;
        };

        // Sizes the bitmap for the size the canvas shows at. A canvas hidden at load (a question a rule shows later)
        // has no size until it shows, and rotating or resizing the page changes it.
        const resize = () => {
            const ratio = window.devicePixelRatio || 1;
            const size = bitmapSize(canvas.clientWidth, canvas.clientHeight, ratio);

            if (!size || (size.width === canvas.width && size.height === canvas.height)) {
                return;
            }

            canvas.width = size.width;
            canvas.height = size.height;
            context.setTransform(ratio, 0, 0, ratio, 0, 0);
            context.lineWidth = 2;
            context.lineCap = 'round';
            context.strokeStyle = getComputedStyle(control).color;
            redraw();
        };

        const point = (event) => {
            const rect = canvas.getBoundingClientRect();

            return { x: event.clientX - rect.left, y: event.clientY - rect.top };
        };

        canvas.addEventListener('pointerdown', (event) => {
            resize();
            drawing = true;
            canvas.setPointerCapture(event.pointerId);
            const { x, y } = point(event);
            context.beginPath();
            context.moveTo(x, y);
        });

        canvas.addEventListener('pointermove', (event) => {
            if (!drawing) {
                return;
            }

            const { x, y } = point(event);
            context.lineTo(x, y);
            context.stroke();
            drawn = true;
        });

        const finish = () => {
            if (!drawing) {
                return;
            }

            drawing = false;

            if (drawn) {
                input.value = canvas.toDataURL('image/png');
                notifyChange(control, control.dataset.questionId);
            }
        };

        canvas.addEventListener('pointerup', finish);
        canvas.addEventListener('pointercancel', finish);

        clear?.addEventListener('click', () => {
            context.clearRect(0, 0, canvas.width, canvas.height);
            input.value = '';
            drawn = false;
            notifyChange(control, control.dataset.questionId);
        });

        if (typeof ResizeObserver === 'function') {
            new ResizeObserver(() => resize()).observe(canvas);
        } else {
            window.addEventListener('resize', resize);
        }

        resize();
    }
}
