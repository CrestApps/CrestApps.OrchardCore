using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.IndexNow;

/// <summary>
/// Tells IndexNow about pages that are published, unpublished or removed, when IndexNow is turned on. Only pages
/// offered to search engines are sent when published; a page that is taken down is sent so engines drop it.
/// </summary>
internal sealed class IndexNowContentHandler : ContentHandlerBase
{
    private readonly IServiceProvider _serviceProvider;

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
        => AddAsync(context.ContentItem, requireVisible: true);

    /// <inheritdoc/>
    public override Task UnpublishedAsync(PublishContentContext context)
        => AddAsync(context.ContentItem, requireVisible: false);

    /// <inheritdoc/>
    public override Task RemovedAsync(RemoveContentContext context)
        => context.NoActiveVersionLeft ? AddAsync(context.ContentItem, requireVisible: false) : Task.CompletedTask;

    private async Task AddAsync(ContentItem contentItem, bool requireVisible)
    {
        var settings = await _serviceProvider.GetRequiredService<ISiteService>().GetSettingsAsync<IndexNowSettings>();

        if (!settings.Enabled)
        {
            return;
        }

        if (requireVisible && !(await _serviceProvider.GetRequiredService<ISeoContentVisibility>().GetVisibilityAsync(contentItem)).IsVisible)
        {
            return;
        }

        var url = await _serviceProvider.GetRequiredService<ContentItemUrlResolver>().GetUrlAsync(contentItem);

        _serviceProvider.GetRequiredService<IndexNowChangeTracker>().Add(url);
    }
}
