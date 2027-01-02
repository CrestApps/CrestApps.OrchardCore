// @ts-check
/*
 * The page's session monitor (session.js), for the scripts that ask the server for something on their own. Where the
 * page has none, such as in a unit test, requests go out as they are and nothing is watched.
 *
 * Bundles import it:  import { pageSession } from '../../../CrestApps.OrchardCore.Resources/Assets/js/session/page-session.js';
 */
import { createSessionMonitor } from './session-monitor.js';

let fallback = null;

export function pageSession() {
    const page = /** @type {any} */ (globalThis);

    // Read on each call: a test replaces fetch.
    fallback ??= createSessionMonitor({ fetch: (...args) => globalThis.fetch(...args) });

    return page.crestAppsSession || fallback;
}
