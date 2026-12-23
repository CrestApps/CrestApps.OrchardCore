// The color scheme picker of a front-end theme's header (ThemeSchemePicker.cshtml). A pick is applied to the page at once
// and kept in a cookie, so the server writes the next page in it. Picking the default scheme removes the cookie, so the
// visitor follows the site again when its default changes.
(() => {
    const oneYearInSeconds = 60 * 60 * 24 * 365;

    const applyScheme = (picker, scheme) => {
        document.documentElement.setAttribute(picker.dataset.schemeAttribute, scheme);

        picker.querySelectorAll('[data-theme-scheme-value]').forEach(option => {
            const isChosen = option.dataset.themeSchemeValue === scheme;

            option.classList.toggle('active', isChosen);
            option.setAttribute('aria-pressed', isChosen ? 'true' : 'false');
        });
    };

    const storeScheme = (picker, scheme) => {
        const name = encodeURIComponent(picker.dataset.cookieName);
        const secure = window.location.protocol === 'https:' ? '; secure' : '';
        const value = scheme === picker.dataset.defaultScheme
            ? '; max-age=0'
            : `${encodeURIComponent(scheme)}; max-age=${oneYearInSeconds}`;

        document.cookie = `${name}=${value}; path=/; samesite=lax${secure}`;
    };

    document.addEventListener('click', event => {
        const option = event.target.closest('[data-theme-scheme-value]');
        const picker = option?.closest('[data-theme-scheme-picker]');

        if (!picker) {
            return;
        }

        applyScheme(picker, option.dataset.themeSchemeValue);
        storeScheme(picker, option.dataset.themeSchemeValue);
    });
})();
