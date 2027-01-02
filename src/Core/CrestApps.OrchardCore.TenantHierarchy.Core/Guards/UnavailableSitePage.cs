using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Guards;

/// <summary>
/// The page the host answers with for a tenant that doesn't run. No theme runs at that moment, so it is a page of its
/// own that follows the reader's light or dark setting. It never says why a site is suspended.
/// </summary>
internal static class UnavailableSitePage
{
    /// <summary>
    /// How long a page about a site that is being created waits before it loads again, in seconds.
    /// </summary>
    internal const int CreationRefreshSeconds = 15;

    private const string Style = """
        :root{color-scheme:light dark}
        body{font-family:system-ui,sans-serif;line-height:1.5;margin:0;min-height:100vh;display:grid;place-items:center;background:Canvas;color:CanvasText}
        main{max-width:32rem;padding:1.5rem;text-align:center}
        h1{font-size:1.5rem;line-height:1.3;margin:0 0 .75rem}
        p{margin:0 0 .75rem}
        .owner{margin-top:2rem;padding-top:1rem;border-top:1px solid GrayText;font-size:.9375rem}
        a{color:LinkText}
        """;

    /// <summary>
    /// Writes the page in the current culture.
    /// </summary>
    /// <param name="site">What to say.</param>
    /// <param name="S">The texts.</param>
    public static string Render(UnavailableSite site, IStringLocalizer S)
    {
        ArgumentNullException.ThrowIfNull(site);
        ArgumentNullException.ThrowIfNull(S);

        var (title, text) = site.State switch
        {
            UnavailableSiteState.Suspended => (S["This site is not available right now"].Value, S["It may be back later."].Value),
            UnavailableSiteState.BeingCreated => (S["This site is being set up"].Value, S["It is usually ready in a few minutes. This page loads again by itself."].Value),
            UnavailableSiteState.Maintenance => (S["This site is down for maintenance"].Value, S["It will be back soon. Try again in a few minutes."].Value),
            _ => (S["This site is not available"].Value, S["It may be paused or no longer exist. If you expected to reach it, contact the people who run it."].Value),
        };
        var culture = CultureInfo.CurrentUICulture;
        var language = string.IsNullOrEmpty(culture.Name) ? "en" : culture.Name;
        var html = new StringBuilder("<!DOCTYPE html><html lang=\"")
            .Append(language)
            .Append(culture.TextInfo.IsRightToLeft ? "\" dir=\"rtl\">" : "\">")
            .Append("<head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><meta name=\"robots\" content=\"noindex\">");

        if (site.State == UnavailableSiteState.BeingCreated)
        {
            html.Append(CultureInfo.InvariantCulture, $"<meta http-equiv=\"refresh\" content=\"{CreationRefreshSeconds}\">");
        }

        html.Append("<title>").Append(WebUtility.HtmlEncode(title)).Append("</title><style>").Append(Style).Append("</style></head><body><main><h1>")
            .Append(WebUtility.HtmlEncode(title)).Append("</h1><p>").Append(WebUtility.HtmlEncode(text)).Append("</p>");

        if (!string.IsNullOrEmpty(site.OwnerUrl))
        {
            html.Append("<p class=\"owner\">").Append(WebUtility.HtmlEncode(S["Do you run this site?"].Value))
                .Append(" <a href=\"").Append(WebUtility.HtmlEncode(site.OwnerUrl)).Append("\" rel=\"nofollow noreferrer\">")
                .Append(WebUtility.HtmlEncode(S["Sign in to see what you can do"].Value)).Append("</a></p>");
        }

        return html.Append("</main></body></html>").ToString();
    }
}
