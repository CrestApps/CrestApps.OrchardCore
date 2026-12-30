using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Workforce.Core.Services;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Portal;
using CrestApps.OrchardCore.Workforce.Services;
using CrestApps.OrchardCore.Workforce.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Workforce.Controllers;

// What makes the portal an installable web app: its manifest and its service worker.
public sealed partial class MyWorkController
{
    /// <summary>
    /// The portal's web app manifest, so it can be installed.
    /// </summary>
    /// <returns>The manifest.</returns>
    [AllowAnonymous]
    [HttpGet("my-work/manifest.webmanifest")]
    public async Task<IActionResult> Manifest()
    {
        var site = await _siteService.GetSiteSettingsAsync();
        var icons = Url.Content("~/CrestApps.OrchardCore.Workforce/portal/");
        var manifest = new
        {
            name = S["My work: {0}", site.SiteName].Value,
            short_name = S["My work"].Value,
            description = S["Your shifts, time off and notifications."].Value,
            start_url = Url.Content("~/Admin/my-work"),
            scope = Url.Content("~/Admin/my-work"),
            display = "standalone",
            background_color = "#ffffff",
            theme_color = "#2b8a3e",
            lang = CultureInfo.CurrentUICulture.Name,
            icons = new object[]
            {
                new { src = icons + "icon-192.png", sizes = "192x192", type = "image/png", purpose = "any" },
                new { src = icons + "icon-512.png", sizes = "512x512", type = "image/png", purpose = "any" },
                new { src = icons + "icon-maskable-512.png", sizes = "512x512", type = "image/png", purpose = "maskable" },
            },
        };

        return new JsonResult(manifest) { ContentType = "application/manifest+json" };
    }

    /// <summary>
    /// The portal's service worker: it shows push notifications and opens their page, and shows a page of its own
    /// when the portal is opened offline.
    /// </summary>
    /// <returns>The script.</returns>
    /// <param name="u">A hash of the signed-in user (see <see cref="GetServiceWorkerUserKey"/>), which names the caches,
    /// so the pages one worker kept offline are never shown to the next one on a shared device.</param>
    [AllowAnonymous]
    [HttpGet("my-work/sw.js")]
    public IActionResult ServiceWorker(string u)
    {
        var userKey = NormalizeServiceWorkerUserKey(u);
        var home = Url.Content("~/Admin/my-work");
        var icon = Url.Content("~/CrestApps.OrchardCore.Workforce/portal/icon-192.png");
        var offline = System.Text.Json.JsonSerializer.Serialize(S["You're offline. 'My work' needs a connection; it will load again once you're back online."].Value);
        var offlinePages = System.Text.Json.JsonSerializer.Serialize(HttpContext.RequestServices.GetService<IOptions<MyWorkOfflineOptions>>()?.Value.Pages.Select(page => Url.Content(page)).ToArray() ?? []);

        // Pages that work offline are fetched from the network first and their last copy kept, with what they
        // loaded; other pages show a message when offline.
        var script = $$"""
            const home = '{{home}}';
            const icon = '{{icon}}';
            const offlinePages = {{offlinePages}};
            const pageCache = 'my-work-pages-v2-{{userKey}}';
            const assetCache = 'my-work-assets-v2-{{userKey}}';
            const isOfflinePage = url => offlinePages.some(page => url.pathname === page || url.pathname.startsWith(page + '/'));
            const offlineMessage = () => new Response(
                '<!doctype html><meta name="viewport" content="width=device-width, initial-scale=1"><title>My Work</title><p style="font-family:system-ui;padding:2rem">' + {{offline}} + '</p>',
                { headers: { 'Content-Type': 'text/html; charset=utf-8' } });
            const networkFirst = (request, cacheName, fallback) => fetch(request).then(response => {
                if (response.ok || response.type === 'opaque') {
                    const copy = response.clone();
                    caches.open(cacheName).then(cache => cache.put(request, copy));
                }
                return response;
            }).catch(() => caches.match(request, { ignoreSearch: cacheName === pageCache }).then(hit => hit || fallback()));
            self.addEventListener('install', event => {
                self.skipWaiting();
                event.waitUntil(caches.open(pageCache).then(cache => Promise.all(offlinePages.map(page => cache.add(page).catch(() => { })))));
            });
            // The caches belong to one user: when another user registers the worker, the previous user's caches go.
            self.addEventListener('activate', event => event.waitUntil(caches.keys()
                .then(keys => Promise.all(keys.filter(key => key.startsWith('my-work-') && key !== pageCache && key !== assetCache).map(key => caches.delete(key))))
                .then(() => self.clients.claim())));
            self.addEventListener('fetch', event => {
                const request = event.request;
                if (request.method !== 'GET') {
                    return;
                }
                const url = new URL(request.url);
                if (request.mode === 'navigate') {
                    event.respondWith(isOfflinePage(url) ? networkFirst(request, pageCache, offlineMessage) : fetch(request).catch(offlineMessage));
                    return;
                }
                if (offlinePages.length > 0 && ['script', 'style', 'font', 'image', 'manifest'].includes(request.destination)) {
                    event.respondWith(networkFirst(request, assetCache, () => Response.error()));
                }
            });
            self.addEventListener('push', event => {
                let data = {};
                try { data = event.data ? event.data.json() : {}; } catch { data = { body: event.data ? event.data.text() : '' }; }
                event.waitUntil(self.registration.showNotification(data.title || 'My Work', { body: data.body || '', icon, badge: icon, data: { url: data.url || home } }));
            });
            self.addEventListener('notificationclick', event => {
                event.notification.close();
                const url = (event.notification.data && event.notification.data.url) || home;
                event.waitUntil(self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then(windows => {
                    for (const client of windows) {
                        if (client.url.includes(home) && 'focus' in client) {
                            client.navigate(url);
                            return client.focus();
                        }
                    }
                    return self.clients.openWindow(url);
                }));
            });
            """;

        Response.Headers.CacheControl = "no-cache";
        Portal.MyWorkSignOut.RememberDevice(Request, Response);

        // The service worker is served here, outside the admin, but looks after the My Work pages in the admin.
        Response.Headers["Service-Worker-Allowed"] = home;

        return Content(script, "text/javascript; charset=utf-8");
    }

    /// <summary>
    /// The key the My Work service worker names its caches with: a short hash of the user and tenant, never the user id.
    /// </summary>
    /// <param name="userId">The signed-in user's id.</param>
    /// <param name="tenantName">The tenant's name.</param>
    public static string GetServiceWorkerUserKey(string userId, string tenantName)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return "anonymous";
        }

        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(tenantName + "|" + userId));

        return Convert.ToHexString(hash, 0, 12).ToLowerInvariant();
    }

    // Only a key this site made reaches the script; anything else falls back to a key of its own.
    internal static string NormalizeServiceWorkerUserKey(string value)
        => !string.IsNullOrEmpty(value) && value.Length <= 64 && value.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c))
            ? value
            : "anonymous";
}
