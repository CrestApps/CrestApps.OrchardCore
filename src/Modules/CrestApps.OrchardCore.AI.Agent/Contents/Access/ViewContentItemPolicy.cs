using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Autoroute;
using CrestApps.OrchardCore.Core.Contents;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentLocalization;
using OrchardCore.ContentLocalization.Models;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Routing;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using System.Security.Claims;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Finds the content item that an ID, a URL, a path, an alias or a handle names, and checks the permission to view it on
/// the version the tool returns. Someone who may view the item but not preview or edit it gets only its published version,
/// and an item that was never published is not found. The translations the call asks for follow the same rule.
/// </summary>
internal sealed class ViewContentItemPolicy : AIToolRecordPolicy<ContentItemMatch>
{
    private const string PublishedVersion = "published";

    private const string SlugPrefix = "slug:";

    private const string AliasPrefix = "alias:";

    private const string ContentItemIdPrefix = "contentitemid:";

    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ViewContentItemPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public ViewContentItemPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService)
    {
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.ViewContent;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeContentTypeDefinitionsAsync(user, Permission, await _contentDefinitionManager.ListTypeDefinitionsAsync(), _contentManager);
    }

    /// <inheritdoc/>
    protected override async ValueTask<ContentItemMatch> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var hasId = context.Arguments.TryGetFirstString("contentItemId", out var contentItemId);
        var hasHandle = context.Arguments.TryGetFirstString("handle", out var handle);

        if (hasId == hasHandle)
        {
            return null;
        }

        if (hasId)
        {
            return await GetAsync(context, contentItemId.Trim(), new ContentItemMatch(null, null));
        }

        handle = handle.Trim();

        var path = GetPath(context.Services, handle);

        if (path == "/")
        {
            var site = await context.Services.GetRequiredService<ISiteService>().GetSiteSettingsAsync();
            var options = context.Services.GetRequiredService<IOptions<AutorouteOptions>>().Value;
            var homepage = new ContentItemMatch(null, null, handle, "homepage", HomeRouteContent.GetJsonPath(site, options));

            contentItemId = HomeRouteContent.GetContentItemId(site, options);

            return contentItemId is null
                ? homepage
                : await GetAsync(context, contentItemId, homepage);
        }

        var handleManager = context.Services.GetRequiredService<IContentHandleManager>();

        foreach (var candidate in GetHandles(handle, path))
        {
            contentItemId = await handleManager.GetContentItemIdAsync(candidate);

            if (!string.IsNullOrEmpty(contentItemId))
            {
                return await GetAsync(context, contentItemId, new ContentItemMatch(null, null, handle, candidate));
            }
        }

        return null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItemMatch record)
    {
        // The address of a home page that is not a content item is public.
        if (record.Current is null)
        {
            return true;
        }

        return await AuthorizationService.AuthorizeAsync(context.User, Permission, GetRequestedVersion(context, record));
    }

    private static ContentItem GetRequestedVersion(AIToolAccessContext context, ContentItemMatch match)
    {
        return context.Arguments.TryGetFirstString("version", out var version) &&
            string.Equals(version.Trim(), PublishedVersion, StringComparison.OrdinalIgnoreCase)
            ? match.Published ?? match.Current
            : match.Current;
    }

    // The answer names each translation of the item, with its title and state, so those the caller may not see are left out.
    private async Task<IReadOnlyList<ContentItem>> GetVisibleTranslationsAsync(AIToolAccessContext context, ContentItem contentItem)
    {
        if (!AgentToolArguments.TryReadStrings(context.Arguments, "include", out var include) ||
            include?.Any(value => string.Equals(value, GetContentItemTool.LocalizationsInclude, StringComparison.OrdinalIgnoreCase)) != true ||
            context.Services.GetService<IContentLocalizationManager>() is not { } localizationManager ||
            !contentItem.TryGet<LocalizationPart>(out var localizationPart) ||
            string.IsNullOrEmpty(localizationPart.LocalizationSet))
        {
            return null;
        }

        var visible = new List<ContentItem>();

        foreach (var translation in (await localizationManager.GetItemsForSetAsync(localizationPart.LocalizationSet)).GroupBy(item => item.ContentItemId))
        {
            var versions = translation.ToList();
            var current = GetCurrentVersion(versions);

            if (!current.Published && !await ContentItemDrafts.MaySeeAsync(AuthorizationService, context.User, current))
            {
                versions.RemoveAll(version => !version.Published);
            }

            if (versions.Count > 0 && await AuthorizationService.AuthorizeAsync(context.User, Permission, GetCurrentVersion(versions)))
            {
                visible.AddRange(versions);
            }
        }

        return visible;
    }

    // The tool shows the latest version of each translation, else another one.
    private static ContentItem GetCurrentVersion(List<ContentItem> versions)
        => versions.Find(version => version.Latest) ?? versions[0];

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        var hasId = context.Arguments.TryGetFirstString("contentItemId", out var contentItemId);
        var hasHandle = context.Arguments.TryGetFirstString("handle", out var handle);

        if (hasId == hasHandle)
        {
            return "Give contentItemId or handle (a URL, a path, an alias or a handle such as slug:about-us), but not both.";
        }

        return hasId
            ? $"The user has no content item with the ID '{contentItemId}' that they may see. Use listContentItems to find the right one."
            : $"The user may see no content item with the handle '{handle}'. A path is matched by the Autoroute feature and an alias by the Alias feature; a content item that was never published has no path yet. Use listContentItems to find it.";
    }

    private async Task<ContentItemMatch> GetAsync(AIToolAccessContext context, string contentItemId, ContentItemMatch match)
    {
        var published = await _contentManager.GetAsync(contentItemId, VersionOptions.Published);
        var latest = await _contentManager.GetAsync(contentItemId, VersionOptions.Latest);

        if (latest is { Published: false } && !await ContentItemDrafts.MaySeeAsync(AuthorizationService, context.User, latest))
        {
            latest = published;
        }

        match = match with
        {
            Published = published,
            Latest = latest,
        };

        return match.Current is null
            ? null
            : match with { Localizations = await GetVisibleTranslationsAsync(context, GetRequestedVersion(context, match)) };
    }

    /// <summary>
    /// Gets the path of a URL or a path, without the address of the site, the base path of the tenant, the query and the
    /// fragment. A handle that is neither gives <see langword="null"/>.
    /// </summary>
    private static string GetPath(IServiceProvider services, string handle)
    {
        string path;

        if (handle.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || handle.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(handle, UriKind.Absolute, out var uri))
            {
                return null;
            }

            path = Uri.UnescapeDataString(uri.AbsolutePath);
        }
        else if (handle.StartsWith("~/", StringComparison.Ordinal))
        {
            path = handle.Substring(1);
        }
        else if (handle.StartsWith('/'))
        {
            path = handle;
        }
        else
        {
            return null;
        }

        var end = path.IndexOfAny(['?', '#']);

        if (end >= 0)
        {
            path = path.Substring(0, end);
        }

        var pathBase = services.GetService<IHttpContextAccessor>()?.HttpContext?.Request.PathBase ?? PathString.Empty;

        if (pathBase.HasValue && new PathString(path).StartsWithSegments(pathBase, StringComparison.OrdinalIgnoreCase, out var remaining))
        {
            path = remaining.Value;
        }

        path = path.TrimEnd('/');

        return path.Length == 0
            ? "/"
            : path;
    }

    /// <summary>
    /// Gets the handles to try, in order. A path is a slug. A handle with a prefix is tried as it is. A bare word is
    /// tried as a slug, then as an alias, then as a content item ID.
    /// </summary>
    private static IEnumerable<string> GetHandles(string handle, string path)
    {
        if (path is not null)
        {
            return [$"{SlugPrefix}{path}"];
        }

        if (handle.Contains(':'))
        {
            return [handle];
        }

        return [$"{SlugPrefix}{handle}", $"{AliasPrefix}{handle}", $"{ContentItemIdPrefix}{handle}"];
    }
}
