using CrestApps.OrchardCore.Seo.Markdown;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using OrchardCore.ContentLocalization.Models;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Seo.LlmsTxt;

/// <summary>
/// Fills <c>llms.txt</c> from the site settings: the title, summary and details, the key links, and one section per
/// chosen content type with its most recently changed public pages.
/// </summary>
internal sealed class SiteSettingsLlmsTxtProvider : ILlmsTxtSectionProvider
{
    private readonly ISiteService _siteService;
    private readonly ISession _session;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ISeoContentVisibility _visibility;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteSettingsLlmsTxtProvider"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="session">The YesSql session.</param>
    /// <param name="contentDefinitionManager">The content definition manager, which gives the content type names.</param>
    /// <param name="visibility">The rule that decides which items may be listed.</param>
    public SiteSettingsLlmsTxtProvider(
        ISiteService siteService,
        ISession session,
        IContentDefinitionManager contentDefinitionManager,
        ISeoContentVisibility visibility)
    {
        _siteService = siteService;
        _session = session;
        _contentDefinitionManager = contentDefinitionManager;
        _visibility = visibility;
    }

    /// <inheritdoc/>
    public int Order => -100;

    /// <inheritdoc/>
    public async Task ContributeAsync(LlmsTxtBuildContext context)
    {
        var settings = await _siteService.GetSettingsAsync<LlmsTxtSettings>();
        var document = context.Document;

        document.Title ??= settings.Title?.Trim();
        document.Summary ??= settings.Summary?.Trim();

        if (!string.IsNullOrWhiteSpace(settings.Details))
        {
            document.Details.Add(settings.Details.Trim());
        }

        var keyLinks = LlmsTxtWriter.ParseLinks(settings.KeyLinks).ToList();

        if (keyLinks.Count > 0)
        {
            var section = document.GetOrAddSection("key-links", string.IsNullOrWhiteSpace(settings.KeyLinksTitle) ? "Key pages" : settings.KeyLinksTitle.Trim(), order: -100);

            foreach (var link in keyLinks)
            {
                link.Url = context.ToAbsoluteUrl(link.Url);
                section.Links.Add(link);
            }
        }

        var limit = Math.Clamp(settings.ItemsPerType, 1, LlmsTxtSettings.MaxItemsPerType);
        var order = 0;

        foreach (var (contentType, optional) in (settings.ContentTypes ?? []).Select(type => (type, false))
            .Concat((settings.OptionalContentTypes ?? []).Select(type => (type, true))))
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            var definition = await _contentDefinitionManager.GetTypeDefinitionAsync(contentType);

            if (definition is null)
            {
                continue;
            }

            var section = document.GetOrAddSection($"type:{definition.Name}", definition.DisplayName, order: ++order);
            section.Optional = optional;

            await AddItemsAsync(section, definition.Name, limit, settings.MarkdownPagesEnabled, context);
        }
    }

    private async Task AddItemsAsync(LlmsTxtSection section, string contentType, int limit, bool markdownPages, LlmsTxtBuildContext context)
    {
        // Items that may not be listed are skipped and do not count, so more are read than the limit.
        var candidates = await _session
            .Query<ContentItem, ContentItemIndex>(index => index.ContentType == contentType && index.Published)
            .OrderByDescending(index => index.ModifiedUtc)
            .Take(limit * 3)
            .ListAsync(context.CancellationToken);

        foreach (var contentItem in candidates)
        {
            if (section.Links.Count >= limit)
            {
                break;
            }

            var visibility = await _visibility.GetVisibilityAsync(contentItem);

            if (!visibility.IsVisible)
            {
                continue;
            }

            section.Links.Add(new LlmsTxtLink
            {
                Title = visibility.Title,
                Url = visibility.Url,
                MarkdownUrl = markdownPages
                    ? MarkdownPageUrls.ToMarkdownUrl(ContentItemUrlResolver.ToAbsoluteUrl(context.BaseUrl, visibility.Path))
                    : null,
                Notes = visibility.Description,
                Culture = contentItem.TryGet<LocalizationPart>(out var localization)
                    ? localization.Culture
                    : null,
                ContentItemId = contentItem.ContentItemId,
                ContentItem = contentItem,
                ModifiedUtc = contentItem.ModifiedUtc,
            });
        }
    }
}
