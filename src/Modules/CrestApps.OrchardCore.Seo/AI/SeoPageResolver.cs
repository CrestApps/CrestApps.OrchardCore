using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Seo.Markdown;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Routing;
using OrchardCore.Environment.Shell;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Finds the content item a page address points to, so a tool can take the page the user is on or a link the user
/// shares: a public URL or path of the site (its Autoroute path, the home page, or its Markdown copy at /path.md), or
/// an admin address that names the item, such as its editor or its SEO report.
/// </summary>
internal static partial class SeoPageResolver
{
    /// <summary>
    /// Gets the id of the content item a tool's arguments name, by <c>contentItemId</c> or by <c>url</c>.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="contentItemId">The id of the content item, if given.</param>
    /// <param name="url">The URL or path of the page, if given.</param>
    /// <returns>The id, or the message to return when no content item was found.</returns>
    public static async Task<(string ContentItemId, string Error)> ResolveAsync(IServiceProvider services, string contentItemId, string url)
    {
        if (!string.IsNullOrEmpty(contentItemId))
        {
            return (contentItemId, null);
        }

        if (string.IsNullOrEmpty(url))
        {
            return (null, "Give the page in contentItemId or in url. For the page the user is on, give the address of that page.");
        }

        var path = await GetPathAsync(services, url);

        if (path is null)
        {
            return (null, $"'{url}' is not an address of this site. Give a URL of this site, a path such as /about, or the id of the content item.");
        }

        if (FindIdInPath(path) is { } id)
        {
            return (id, null);
        }

        if (MarkdownPageUrls.TryGetPagePath(path, out var pagePath))
        {
            path = pagePath;
        }

        path = path.Length > 1 ? path.TrimEnd('/') : path;

        if (path is "" or "/")
        {
            var site = await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync();

            return site.HomeRoute is not null && site.HomeRoute.TryGetValue("contentItemId", out var homeId) && !string.IsNullOrEmpty(homeId?.ToString())
                ? (homeId.ToString(), null)
                : (null, "The home page of this site is not a content item, so it has no SEO audit.");
        }

        if (services.GetService<IAutorouteEntries>() is not { } entries)
        {
            return (null, "Pages are found by their address only when the Autoroute feature is enabled. Give the id of the content item instead.");
        }

        var (found, entry) = await entries.TryGetEntryByPathAsync(path);

        return found && string.IsNullOrEmpty(entry.JsonPath) && !string.IsNullOrEmpty(entry.ContentItemId)
            ? (entry.ContentItemId, null)
            : (null, $"No content item has the address '{path}'. Find the page with findSeoPages or searchForContentItems.");
    }

    /// <summary>
    /// Gets the path of an address, relative to the tenant, or <see langword="null"/> when it is an address of another
    /// site.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="url">The URL or path.</param>
    /// <returns>The path, starting with a slash, without the query and the fragment.</returns>
    internal static async Task<string> GetPathAsync(IServiceProvider services, string url)
    {
        url = url.Trim();

        string path;

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            var baseUrl = await services.GetRequiredService<ContentItemUrlResolver>().GetBaseUrlAsync();

            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var site) || !string.Equals(site.Host, uri.Host, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            path = uri.AbsolutePath;
        }
        else if (url.Contains("://", StringComparison.Ordinal) || url.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }
        else
        {
            var end = url.IndexOfAny(['?', '#']);

            path = end >= 0 ? url[..end] : url;
            path = path.StartsWith('/') ? path : "/" + path;
        }

        path = Uri.UnescapeDataString(path);

        // The page addresses of a tenant with a URL prefix start with the prefix; Autoroute knows the paths without it.
        var prefix = services.GetService<ShellSettings>()?.RequestUrlPrefix;

        if (!string.IsNullOrEmpty(prefix))
        {
            var tenantPath = "/" + prefix.Trim('/');

            if (path.Equals(tenantPath, StringComparison.OrdinalIgnoreCase))
            {
                return "/";
            }

            if (path.StartsWith(tenantPath + "/", StringComparison.OrdinalIgnoreCase))
            {
                path = path[tenantPath.Length..];
            }
        }

        return path;
    }

    /// <summary>
    /// Finds a content item id in an address that names one: a content item's editor or display address
    /// (/Admin/Contents/ContentItems/{id}/Edit, /Contents/ContentItems/{id}) or its SEO report (/Admin/seo/pages/{id}).
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The id, or <see langword="null"/>.</returns>
    internal static string FindIdInPath(string path)
    {
        var match = ContentItemPath().Match(path ?? string.Empty);

        return match.Success ? match.Groups["id"].Value : null;
    }

    [GeneratedRegex(@"/(?:ContentItems|seo/pages)/(?<id>[A-Za-z0-9]{10,64})(?:/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ContentItemPath();
}
