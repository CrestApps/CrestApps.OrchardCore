// On a phone the menus of the header open over the page, below their link (theme.scss). A menu that would leave the screen
// there is moved up until all of it is on the screen.
(() => {
    const gap = 8;

    const keepOnScreen = menu => {
        menu.style.marginTop = '';

        const style = getComputedStyle(menu);

        if (style.position !== 'fixed') {
            return;
        }

        const { top, height } = menu.getBoundingClientRect();
        const highest = window.innerHeight - gap - height;

        if (top > highest) {
            menu.style.marginTop = `${parseFloat(style.marginTop) + Math.max(gap, highest) - top}px`;
        }
    };

    document.addEventListener('shown.bs.dropdown', event => {
        const menu = event.target.closest('.cs-navbar .dropdown')?.querySelector('.dropdown-menu');

        if (menu) {
            keepOnScreen(menu);
        }
    });

    window.addEventListener('resize', () => document.querySelectorAll('.cs-navbar .dropdown-menu.show').forEach(keepOnScreen));
})();
