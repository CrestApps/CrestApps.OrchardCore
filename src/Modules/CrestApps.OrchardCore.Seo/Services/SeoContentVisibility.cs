using System.Security.Claims;
using CrestApps.OrchardCore.Seo.Models;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Seo.Models;
using OrchardCore.Sitemaps.Aspects;

namespace CrestApps.OrchardCore.Seo.Services;

/// <summary>
/// The one rule that decides whether a content item is a public page offered to search engines and AI agents.
/// </summary>
internal sealed class SeoContentVisibility : ISeoContentVisibility
{
    private static readonly ClaimsPrincipal _anonymous = new(new ClaimsIdentity());

    private readonly IAuthorizationService _authorizationService;
    private readonly IContentManager _contentManager;
    private readonly ContentItemUrlResolver _urlResolver;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeoContentVisibility"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service, which tells whether anonymous visitors may view an item.</param>
    /// <param name="contentManager">The content manager, which gives the sitemap aspect of an item.</param>
    /// <param name="urlResolver">The resolver of content item URLs.</param>
    public SeoContentVisibility(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        ContentItemUrlResolver urlResolver)
    {
        _authorizationService = authorizationService;
        _contentManager = contentManager;
        _urlResolver = urlResolver;
    }

    /// <inheritdoc/>
    public async Task<SeoContentVisibilityResult> GetVisibilityAsync(ContentItem contentItem)
    {
        ArgumentNullException.ThrowIfNull(contentItem);

        if (!contentItem.Published)
        {
            return SeoContentVisibilityResult.Excluded(SeoContentExclusionReason.NotPublished);
        }

        if (contentItem.TryGet<SearchOptimizationPart>(out var optimization) && optimization.ExcludeFromAI)
        {
            return SeoContentVisibilityResult.Excluded(SeoContentExclusionReason.ExcludedByEditor);
        }

        contentItem.TryGet<SeoMetaPart>(out var seo);

        if (seo is not null && (!seo.Render || IsNoIndex(seo.MetaRobots)))
        {
            return SeoContentVisibilityResult.Excluded(SeoContentExclusionReason.NoIndex);
        }

        if ((await _contentManager.PopulateAspectAsync<SitemapMetadataAspect>(contentItem)).Exclude)
        {
            return SeoContentVisibilityResult.Excluded(SeoContentExclusionReason.ExcludedFromSitemap);
        }

        var path = await _urlResolver.GetPathAsync(contentItem);

        if (string.IsNullOrEmpty(path))
        {
            return SeoContentVisibilityResult.Excluded(SeoContentExclusionReason.NoUrl);
        }

        if (!await _authorizationService.AuthorizeAsync(_anonymous, CommonPermissions.ViewContent, contentItem))
        {
            return SeoContentVisibilityResult.Excluded(SeoContentExclusionReason.NotPublic);
        }

        var baseUrl = await _urlResolver.GetBaseUrlAsync();
        var canonical = seo?.Canonical?.Trim();

        return new SeoContentVisibilityResult
        {
            Url = !string.IsNullOrEmpty(canonical)
                ? ContentItemUrlResolver.ToAbsoluteUrl(baseUrl, canonical)
                : ContentItemUrlResolver.ToAbsoluteUrl(baseUrl, path),
            Path = path,
            Title = !string.IsNullOrWhiteSpace(seo?.PageTitle)
                ? seo.PageTitle.Trim()
                : contentItem.DisplayText,
            Description = seo?.MetaDescription?.Trim(),
        };
    }

    /// <summary>
    /// Decides whether a robots meta value asks search engines not to index the page.
    /// </summary>
    /// <param name="metaRobots">The robots meta value, such as <c>noindex, follow</c>.</param>
    /// <returns><see langword="true"/> when the page is not to be indexed.</returns>
    internal static bool IsNoIndex(string metaRobots)
        => !string.IsNullOrWhiteSpace(metaRobots) &&
            metaRobots
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(value => value.Equals("noindex", StringComparison.OrdinalIgnoreCase) || value.Equals("none", StringComparison.OrdinalIgnoreCase));
}
