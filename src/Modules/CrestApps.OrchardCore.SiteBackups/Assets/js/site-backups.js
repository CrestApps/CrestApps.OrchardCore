// The backups of a site: reads again how a backup that waits or is being taken stands, and shows the page anew once it
// ended.
(function () {
    'use strict';

    const pollDelay = 3000;

    function initialize() {
        const list = document.querySelector('[data-site-backup-status]');

        if (!list) {
            return;
        }

        async function read() {
            try {
                const response = await fetch(list.dataset.siteBackupStatus, { headers: { Accept: 'application/json' }, credentials: 'same-origin' });

                if (response.ok && !response.redirected && !(await response.json()).isOpen) {
                    window.location.reload();

                    return;
                }
            } catch { /* the next turn tries again */ }

            window.setTimeout(read, pollDelay);
        }

        window.setTimeout(read, pollDelay);
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initialize, { once: true });
    } else {
        initialize();
    }
})();
