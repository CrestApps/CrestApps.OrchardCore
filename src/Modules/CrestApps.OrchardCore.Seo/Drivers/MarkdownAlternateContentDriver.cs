using CrestApps.OrchardCore.Seo.Markdown;
using CrestApps.OrchardCore.Seo.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.ResourceManagement;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.Drivers;

/// <summary>
/// Points a public page to its Markdown version with a <c>link</c> element and a <c>Link</c> header, so an agent that
/// opens the page finds it. It follows the rule of the structured data: the first content item displayed in the
/// <c>Detail</c> display type, which is not a widget.
/// </summary>
internal sealed class MarkdownAlternateContentDriver : ContentDisplayDriver
{
    private readonly ISiteService _siteService;
    private readonly ISeoContentVisibility _visibility;
    private readonly IResourceManager _resourceManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    private bool _primaryContentRendered;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarkdownAlternateContentDriver"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="visibility">The rule that decides which items are public pages.</param>
    /// <param name="resourceManager">The resource manager, which writes the <c>link</c> element.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    public MarkdownAlternateContentDriver(
        ISiteService siteService,
        ISeoContentVisibility visibility,
        IResourceManager resourceManager,
        IHttpContextAccessor httpContextAccessor)
    {
        _siteService = siteService;
        _visibility = visibility;
        _resourceManager = resourceManager;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> DisplayAsync(ContentItem contentItem, BuildDisplayContext context)
    {
        if (_primaryContentRendered)
        {
            return null;
        }

        _primaryContentRendered = true;

        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is null ||
            context.DisplayType != OrchardCoreConstants.DisplayType.Detail ||
            context.Shape.TryGetProperty(nameof(ContentTypeSettings.Stereotype), out string _) ||
            AdminAttribute.IsApplied(httpContext))
        {
            return null;
        }

        var settings = await _siteService.GetSettingsAsync<LlmsTxtSettings>();

        if (!settings.MarkdownPagesEnabled)
        {
            return null;
        }

        var visibility = await _visibility.GetVisibilityAsync(contentItem);

        if (!visibility.IsVisible)
        {
            return null;
        }

        // The same URL answers with Markdown to a request that accepts it, so a cache must keep the two apart.
        if (!httpContext.Response.HasStarted)
        {
            httpContext.Response.Headers.Append(HeaderNames.Vary, HeaderNames.Accept);
        }

        if (!settings.AdvertiseMarkdown)
        {
            return null;
        }

        var markdownUrl = MarkdownPageUrls.ToMarkdownUrl(visibility.Path);

        _resourceManager.RegisterLink(new LinkEntry
        {
            Rel = "alternate",
            Type = MarkdownPageMiddleware.MarkdownMediaType,
            Href = markdownUrl,
        });

        if (!httpContext.Response.HasStarted)
        {
            httpContext.Response.Headers.Append("Link", $"<{markdownUrl}>; rel=\"alternate\"; type=\"{MarkdownPageMiddleware.MarkdownMediaType}\"");
        }

        return null;
    }
}
