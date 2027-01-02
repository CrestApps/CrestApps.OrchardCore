/*
 * A new tax election on a pay profile: shows the fields of the certificate of the jurisdiction typed.
 */
(function () {
    var input = document.querySelector('[data-election-jurisdiction]');
    var fields = document.querySelector('[data-election-fields]');

    if (!input || !fields) {
        return;
    }

    var sets = Array.from(document.querySelectorAll('template[data-election-set]'));
    var shown = null;

    // As the server finds a certificate: the jurisdiction's own, else the longest pattern that starts it, else any.
    function find(jurisdiction) {
        var best = null;
        var bestScore = -2;

        sets.forEach(function (set) {
            var pattern = set.dataset.electionSet.toUpperCase();
            var score = pattern === jurisdiction ? 1000
                : pattern === '*' ? -1
                : pattern.endsWith('*') && jurisdiction.startsWith(pattern.slice(0, -1)) ? pattern.length - 1
                : -2;

            if (score > bestScore) {
                best = set;
                bestScore = score;
            }
        });

        return best;
    }

    function show() {
        var jurisdiction = input.value.trim().toUpperCase();
        var set = jurisdiction ? find(jurisdiction) : null;

        if (set && set !== shown) {
            fields.innerHTML = set.innerHTML;
            shown = set;
        }
    }

    shown = input.value ? find(input.value.trim().toUpperCase()) : null;
    input.addEventListener('input', show);
    input.addEventListener('change', show);
})();
