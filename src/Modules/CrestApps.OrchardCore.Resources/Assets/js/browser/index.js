// crestapps-browser: the small helpers every CrestApps page script needs, in one place and exposed as window.crestapps,
// instead of a copy per module that each behaved a little differently. Require the resource and use them:
//
//   crestapps.html.escape(value)                 & < > " '
//   crestapps.html.groupedOptions(items, groupOf)
//                                                the grouped, escaped <option> list of a <select>
//   crestapps.text.format(template, ...args)     '{0} of {1}'
//   crestapps.text.slug(title)                   'My Agent' -> 'my-agent'
//   crestapps.http.request(url, { method, json, form, signal })
//   crestapps.confirm(title, message)            the admin theme's dialog in the admin, the browser's confirm elsewhere
//
// It also binds <form data-confirm="..."> and <button type="submit" data-confirm="..."> (asks before submitting, with
// data-confirm-title, data-confirm-ok and data-confirm-cancel optional), <form data-once> (submits once) and
// <div data-enter-box> (Enter in its field presses its own submit button, not the form's first one), and gives the admin
// theme's dialog the data-confirm question of a [data-url-af~="RemoveUrl"] link or button escaped.
//
// On fields, it shows what belongs to the chosen option (data-shows, data-shown-by, data-shown-for), makes the fields
// of a sidebar part of the page's form (data-fields-of) and fills a technical name from a title
// (data-technical-name-of); see fields.js.
import { bindForms, bindRemoveLinks, confirmAction } from './confirm.js';
import { bindEnterBoxes } from './enter.js';
import { bindOutsideFields, bindShownFields, bindTechnicalNames } from './fields.js';
import { escapeHtml, groupedOptions } from './html.js';
import { antiforgeryToken, HttpError, request } from './http.js';
import { format, slug } from './text.js';

(function (window, document) {
    'use strict';

    // Required by several shapes on one page, the script can be included more than once; bind the forms once.
    if (window.crestapps && window.crestapps.http) {
        return;
    }

    window.crestapps = Object.assign(window.crestapps || {}, {
        html: { escape: escapeHtml, groupedOptions },
        text: { format, slug },
        http: { request, HttpError, antiforgeryToken },
        confirm: confirmAction,
    });

    bindForms(document);
    bindRemoveLinks(document);
    bindEnterBoxes(document);

    const bindFields = () => {
        bindShownFields(document);
        bindOutsideFields(document);
        bindTechnicalNames(document);
    };

    // The scripts a field needs, such as the technical name generator, may come after this one.
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', bindFields, { once: true });
    } else {
        bindFields();
    }
})(window, document);
