/*
 * A list's filter that is part of the page's address: choosing a value opens the page with it. The attribute names the
 * query parameter, such as data-query-filter="year".
 */
(() => {
    document.querySelectorAll('[data-query-filter]').forEach(select => {
        select.addEventListener('change', () => {
            const url = new URL(window.location.href);
            url.searchParams.set(select.dataset.queryFilter, select.value);
            window.location.href = url.toString();
        });
    });
})();
