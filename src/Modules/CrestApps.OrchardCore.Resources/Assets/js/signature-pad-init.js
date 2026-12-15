// The signature-pad resource: wires every pad the SignaturePad shape rendered once the page is ready, and exposes the
// functions as window.CrestAppsSignaturePad for a page that adds a pad later.
import { attachSignaturePad, bitmapSize, initSignaturePads } from './signature-pad.js';

const ready = (callback) => {
    if (document.readyState !== 'loading') {
        callback();

        return;
    }

    document.addEventListener('DOMContentLoaded', callback, { once: true });
};

ready(() => initSignaturePads(document));

export { attachSignaturePad, bitmapSize, initSignaturePads };
