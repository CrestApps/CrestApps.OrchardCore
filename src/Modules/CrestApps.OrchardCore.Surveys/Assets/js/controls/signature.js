// Lets a respondent sign on a canvas with a finger, a pen or the mouse, and keeps the drawing as a PNG data URL in the
// question's hidden input. The pad itself is the shared signature pad of the Resources module.
import { attachSignaturePad, bitmapSize } from '../../../../CrestApps.OrchardCore.Resources/Assets/js/signature-pad.js';
import { notifyChange } from './survey-change.js';

export { bitmapSize };

export function initSignatures(root) {
    for (const control of root.querySelectorAll('[data-survey-signature]')) {
        // Initialized once, however often the page's controls are initialized.
        attachSignaturePad(control, {
            readyKey: 'surveyControlReady',
            onChange: () => notifyChange(control, control.dataset.questionId),
        });
    }
}
