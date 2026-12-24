using CrestApps.OrchardCore.Omnichannel.Core.Models;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Quotes;

/// <summary>
/// Gives an opportunity the amounts of its primary quote when it is published: a draft keeps those it was started with.
/// </summary>
internal sealed class OpportunityQuoteContentHandler : ContentHandlerBase
{
    public override Task PublishedAsync(PublishContentContext context)
    {
        if (context.ContentItem.Has<OpportunityPart>())
        {
            OpportunityQuoteService.SyncLater(context.ContentItem.ContentItemId);
        }

        return Task.CompletedTask;
    }
}
