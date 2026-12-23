using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Quotes;

/// <summary>
/// Keeps an opportunity's quote amounts in step when one of its draft quotes is created, changed or deleted.
/// </summary>
internal sealed class OpportunityQuoteHandler : CatalogEntryHandlerBase<Estimate>
{
    public override Task CreatedAsync(CreatedContext<Estimate> context, CancellationToken cancellationToken = default)
        => Sync(context.Model);

    public override Task UpdatedAsync(UpdatedContext<Estimate> context, CancellationToken cancellationToken = default)
        => Sync(context.Model);

    public override Task DeletedAsync(DeletedContext<Estimate> context, CancellationToken cancellationToken = default)
        => Sync(context.Model);

    private static Task Sync(Estimate estimate)
    {
        OpportunityQuoteService.SyncLater(estimate?.OpportunityId);

        return Task.CompletedTask;
    }
}
