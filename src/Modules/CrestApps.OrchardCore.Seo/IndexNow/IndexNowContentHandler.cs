using CrestApps.OrchardCore.Seo.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.IndexNow;

/// <summary>
/// Tells IndexNow about pages that are published, unpublished or removed, when IndexNow is turned on. Only pages
/// offered to search engines are sent when published, and a public page that is taken down is sent so engines drop it.
/// </summary>
internal sealed class IndexNowContentHandler : ContentHandlerBase
{
    private readonly IServiceProvider _serviceProvider;
    private readonly Dictionary<string, string> _leaving = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="IndexNowContentHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The services, resolved when needed to avoid a dependency cycle with the content
    /// manager.</param>
    public IndexNowContentHandler(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <inheritdoc/>
    public override Task PublishedAsync(PublishContentContext context)
        => AddIfPublicAsync(context.ContentItem);

    /// <inheritdoc/>
    public override Task UnpublishingAsync(PublishContentContext context)
        => RememberIfPublicAsync(context.ContentItem);

    /// <inheritdoc/>
    public override Task UnpublishedAsync(PublishContentContext context)
    {
        SendRemembered(context.ContentItem.ContentItemId);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override async Task RemovingAsync(RemoveContentContext context)
    {
        var published = await _serviceProvider.GetRequiredService<IContentManager>().GetAsync(context.ContentItem.ContentItemId, VersionOptions.Published);

        if (published is not null)
        {
            await RememberIfPublicAsync(published);
        }
    }

    /// <inheritdoc/>
    public override Task RemovedAsync(RemoveContentContext context)
    {
        if (context.NoActiveVersionLeft)
        {
            SendRemembered(context.ContentItem.ContentItemId);
        }

        return Task.CompletedTask;
    }

    private async Task AddIfPublicAsync(ContentItem contentItem)
    {
        var url = await GetPublicUrlAsync(contentItem);

        if (url is not null)
        {
            _serviceProvider.GetRequiredService<IndexNowChangeTracker>().Add(url);
        }
    }

    // A page that goes away is sent only when it was public before the change, with the address it had then: an
    // unpublished or removed item has no page left to find the address of, and a page nobody could see must not be
    // announced to search engines.
    private async Task RememberIfPublicAsync(ContentItem contentItem)
    {
        var url = await GetPublicUrlAsync(contentItem);

        if (url is not null)
        {
            _leaving[contentItem.ContentItemId] = url;
        }
    }

    private void SendRemembered(string contentItemId)
    {
        if (_leaving.Remove(contentItemId, out var url))
        {
            _serviceProvider.GetRequiredService<IndexNowChangeTracker>().Add(url);
        }
    }

    private async Task<string> GetPublicUrlAsync(ContentItem contentItem)
    {
        var settings = await _serviceProvider.GetRequiredService<ISiteService>().GetSettingsAsync<IndexNowSettings>();

        if (!settings.Enabled)
        {
            return null;
        }

        var visibility = await _serviceProvider.GetRequiredService<ISeoContentVisibility>().GetVisibilityAsync(contentItem);

        return visibility.IsVisible ? visibility.Url : null;
    }
}
