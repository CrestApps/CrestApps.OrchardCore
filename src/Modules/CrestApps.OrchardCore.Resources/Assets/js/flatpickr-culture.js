window.flatpickrCulture = function () {
    var machineDateFormat = "Y-m-d";
    var machineDateTimeFormat = "Y-m-d\\TH:i";

    // Sanitize a pattern string by removing HTML entities (injected by Razor's
    // HTML-encoding inside <script> tags), unicode spaces, and bidi marks.
    // This is the critical fix: on Linux/ICU, .NET's ShortTimePattern may contain
    // \u202F (narrow no-break space). Razor HTML-encodes it to "&#x202F;" and the
    // literal "F" in that entity would be interpreted by flatpickr as "full month name".
    function sanitize(pattern) {
        if (!pattern) return "";
        return pattern
            .replace(/&#x[0-9a-fA-F]+;?/g, " ")
            .replace(/&#\d+;?/g, " ")
            .replace(/[\u00a0\u1680\u2000-\u200a\u202f\u205f\u3000]/g, " ")
            .replace(/[\u200e\u200f\u202a-\u202e\u2066-\u2069]/g, "")
            .replace(/\s+/g, " ")
            .trim();
    }

    function datePatternToFlatpickr(pattern) {
        var p = sanitize(pattern);
        if (!p) return machineDateFormat;

        // Convert C# date tokens to flatpickr tokens.
        // Use placeholders (\x01, \x02) to prevent cascade replacements.
        /* eslint-disable no-control-regex -- the control characters are the placeholders. */
        return p
            .replace(/yyyy/g, "Y").replace(/yy/g, "y")
            .replace(/MMMM/g, "F").replace(/MMM/g, "M")
            .replace(/MM/g, "\x01").replace(/M/g, "n").replace(/\x01/g, "m")
            .replace(/dddd/g, "l").replace(/ddd/g, "D")
            .replace(/dd/g, "\x02").replace(/d/g, "j").replace(/\x02/g, "d");
        /* eslint-enable no-control-regex */
    }

    function timePatternToFlatpickr(pattern) {
        var p = sanitize(pattern);
        if (!p) return "H:i";

        // Detect 12-hour format: Windows uses "tt", ICU uses "a" or "B".
        var is12hr = /t|a/i.test(p);

        // Remove quoted literals and era designators.
        p = p.replace(/'[^']*'/g, "").replace(/g+/gi, "");

        // Minutes: mm or m → i
        p = p.replace(/mm/g, "i").replace(/m/g, "i");

        if (is12hr) {
            p = p.replace(/[hH]+/g, "h");
            p = p.replace(/tt|t|a+|b+|B+/gi, "K");
        } else {
            p = p.replace(/[hH]+/g, "H");
            p = p.replace(/tt|t|a+|b+|B+/gi, "");
        }

        // Clean up any leftover whitespace.
        return p.replace(/\s+/g, " ").trim();
    }

    function pad(v) {
        return v.toString().padStart(2, "0");
    }

    function formatMachineDate(date) {
        if (!(date instanceof Date) || isNaN(date.getTime())) return "";
        return date.getFullYear() + "-" + pad(date.getMonth() + 1) + "-" + pad(date.getDate());
    }

    function formatMachineDateTime(date) {
        if (!(date instanceof Date) || isNaN(date.getTime())) return "";
        return formatMachineDate(date) + "T" + pad(date.getHours()) + ":" + pad(date.getMinutes());
    }

    // flatpickr hides the field and shows a second box in the reader's date format, which nothing on the page names. The
    // field's label, or the name it has for screen readers, goes to the box the reader sees, and a date put there by a
    // script reaches the field.
    function connectShownBox(selectedDates, value, picker) {
        var field = picker.input;
        var shown = picker.altInput;

        if (!shown) return;

        var label = field.id ? document.querySelector('label[for="' + CSS.escape(field.id) + '"]') : null;

        if (label) {
            shown.id = field.id + "-shown";
            label.htmlFor = shown.id;
        }

        ["aria-label", "aria-labelledby", "aria-describedby"].forEach(function (name) {
            if (field.hasAttribute(name)) shown.setAttribute(name, field.getAttribute(name));
        });

        // flatpickr reads a typed date only when the box loses focus. A script that fills the box, such as the AI chat's,
        // only raises a change, and the form would still post the old date.
        shown.addEventListener("change", function () {
            if (shown.value.trim() !== (field.value ? picker.formatDate(picker.selectedDates[0], picker.config.altFormat) : "")) {
                picker.setDate(shown.value, true, picker.config.altFormat);
            }
        });
    }

    function createLocalizedDateConfig(csharpDatePattern, options) {
        var altFormat = datePatternToFlatpickr(csharpDatePattern);

        return Object.assign({
            allowInput: true,
            dateFormat: machineDateFormat,
            altInput: true,
            altFormat: altFormat,
            onReady: connectShownBox
        }, options || {});
    }

    function createLocalizedDateTimeConfig(csharpDatePattern, csharpTimePattern, options) {
        var dp = datePatternToFlatpickr(csharpDatePattern);
        var tp = timePatternToFlatpickr(csharpTimePattern);
        var is24hr = tp.indexOf("K") === -1;

        return Object.assign({
            enableTime: true,
            time_24hr: is24hr,
            allowInput: true,
            dateFormat: machineDateTimeFormat,
            altInput: true,
            altFormat: dp + " " + tp,
            onReady: connectShownBox
        }, options || {});
    }

    function createFlatpickrDateTimePattern(csharpDatePattern, csharpTimePattern) {
        var dp = datePatternToFlatpickr(csharpDatePattern);
        var tp = timePatternToFlatpickr(csharpTimePattern);
        return {
            datePattern: dp,
            timePattern: tp,
            dateTimePattern: dp + " " + tp,
            time24hr: tp.indexOf("K") === -1
        };
    }

    return {
        machineDateFormat: machineDateFormat,
        machineDateTimeFormat: machineDateTimeFormat,
        createLocalizedDateConfig: createLocalizedDateConfig,
        createLocalizedDateTimeConfig: createLocalizedDateTimeConfig,
        createFlatpickrDateTimePattern: createFlatpickrDateTimePattern,
        formatMachineDate: formatMachineDate,
        formatMachineDateTime: formatMachineDateTime
    };
}();
