using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Settings;
using CrestApps.OrchardCore.Seo.Models;

namespace CrestApps.OrchardCore.Seo.Audits;

/// <summary>
/// Marks a page for an audit when its item is published, so the background task audits it within minutes, and
/// forgets the audit of an item that is unpublished, removed or excluded from audits. The audit itself never runs in the editor's request.
/// </summary>
internal sealed class SeoAuditContentHandler : ContentHandlerBase
{
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeoAuditContentHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The service provider, which gives the audit service only when it is needed.</param>
    public SeoAuditContentHandler(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <inheritdoc/>
    public override async Task PublishedAsync(PublishContentContext context)
    {
        // An item now kept out of the audits drops the audit it had, so the reports stop counting it.
        if (context.ContentItem.TryGet<SearchOptimizationPart>(out var optimization) && optimization.ExcludeFromAudits)
        {
            await _serviceProvider.GetRequiredService<SeoAuditService>().RemoveAsync(context.ContentItem.ContentItemId);

            return;
        }

        var settings = await _serviceProvider.GetRequiredService<ISiteService>().GetSettingsAsync<SeoAuditSettings>();

        if (!settings.AuditOnPublish)
        {
            return;
        }

        var audits = _serviceProvider.GetRequiredService<SeoAuditService>();

        if (await audits.IsAuditedTypeAsync(context.ContentItem.ContentType))
        {
            await audits.MarkAsync(context.ContentItem);
        }
    }

    /// <inheritdoc/>
    public override Task UnpublishedAsync(PublishContentContext context)
        => _serviceProvider.GetRequiredService<SeoAuditService>().RemoveAsync(context.ContentItem.ContentItemId);

    /// <inheritdoc/>
    public override Task RemovedAsync(RemoveContentContext context)
        => context.NoActiveVersionLeft
            ? _serviceProvider.GetRequiredService<SeoAuditService>().RemoveAsync(context.ContentItem.ContentItemId)
            : Task.CompletedTask;
}
