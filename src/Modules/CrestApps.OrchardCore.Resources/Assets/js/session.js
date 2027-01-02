// @ts-check
/*
 * The page's one session monitor (see session/session-monitor.js), and the notice that says the session ended. Pages
 * put the notice on themselves with the SessionNotice view component; its texts and addresses come from there.
 *
 * The notice sits above the page's content and stays in view while the page scrolls. It takes its own room, so it
 * covers neither the content nor a field the person is typing in, and it takes no focus unless the person sent a form.
 */
import { createSessionMonitor } from './session/session-monitor.js';

(() => {
    const page = /** @type {any} */ (window);

    if (page.crestAppsSession) {
        return;
    }

    const source = document.querySelector('[data-session-notice]');
    const region = source?.querySelector('[data-session-notice-region]');

    // How far down a theme's fixed or sticky top bar reaches.
    const topOffset = () => Math.max(0, ...[...document.querySelectorAll('.fixed-top, body > .sticky-top')]
        .filter((bar) => ['fixed', 'sticky'].includes(getComputedStyle(bar).position))
        .map((bar) => bar.getBoundingClientRect().height));

    const show = (state) => {
        const template = source?.querySelector(`template[data-session-notice-text="${state}"]`);

        if (!region) {
            return;
        }

        region.replaceChildren();
        document.documentElement.style.scrollPaddingTop = '';

        if (!template) {
            return;
        }

        const top = topOffset();

        region.append(/** @type {HTMLTemplateElement} */ (template).content.cloneNode(true));
        /** @type {HTMLElement} */ (region).style.top = `${top}px`;
        region.querySelector('[data-session-notice-reload]')?.addEventListener('click', () => window.location.reload());

        // A field that gets the focus scrolls to below the notice.
        document.documentElement.style.scrollPaddingTop = `${top + region.getBoundingClientRect().height}px`;

        // The field the person is in stays in view: on a phone it may be right where the notice came.
        const field = document.activeElement;
        const box = field && field !== document.body ? field.getBoundingClientRect() : null;
        const notice = region.getBoundingClientRect();

        if (box && box.top < notice.bottom && box.bottom > notice.top) {
            field?.scrollIntoView({ block: 'nearest', behavior: 'instant' });
        }
    };

    const monitor = createSessionMonitor({
        fetch: window.fetch.bind(window),
        stateUrl: source?.getAttribute('data-state-url') || '',
        activityUrl: source?.getAttribute('data-activity-url') || '',
        user: source?.getAttribute('data-user') || '',
        onChange: show,
    });

    const focusNotice = () => /** @type {HTMLElement} */ (region?.querySelector('a, button'))?.focus();

    page.crestAppsSession = {
        ...monitor,
        guardForm: (form) => monitor.guardForm(form, focusNotice),
        guardSend: (input, button) => monitor.guardSend(input, button, focusNotice),
    };

    // Work that makes no request is reported as the person's activity: data-session-activity names the events, or none
    // for the usual ones of typing. data-session-guard keeps a form on the page when the session ended.
    document.querySelectorAll('[data-session-activity]').forEach((element) => {
        const events = (element.getAttribute('data-session-activity') || '').split(' ').filter(Boolean);

        if (events.length > 0) {
            monitor.trackActivity(element, events);
        } else {
            monitor.trackActivity(element);
        }
    });
    document.querySelectorAll('form[data-session-guard]').forEach((form) => page.crestAppsSession.guardForm(form));

    if (!region) {
        return;
    }

    // In place before it says anything, so a screen reader announces the text when it comes.
    (document.querySelector('.ta-content-column') || document.querySelector('main') || document.body).prepend(region);

    // The person comes back: after signing in on another tab, or to a page whose session ended while they were away.
    const comeBack = () => {
        if (!document.hidden) {
            monitor.lookAgain();
        }
    };

    window.addEventListener('focus', comeBack);
    window.addEventListener('pageshow', comeBack);
    window.addEventListener('online', monitor.lookAgain);
    document.addEventListener('visibilitychange', comeBack);
    monitor.watch();
})();
