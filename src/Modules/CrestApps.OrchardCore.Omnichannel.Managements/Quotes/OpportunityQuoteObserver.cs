using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Quotes;

/// <summary>
/// Keeps an opportunity's quote amounts in step when one of its quotes is sent, answered, canceled, expires or is invoiced.
/// </summary>
internal sealed class OpportunityQuoteObserver : IEstimateObserver
{
    public Task SentAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Sync(estimate);

    public Task OptionsChosenAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Sync(estimate);

    public Task AcceptedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Sync(estimate);

    public Task DeclinedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Sync(estimate);

    public Task ExpiredAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Sync(estimate);

    public Task CanceledAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Sync(estimate);

    public Task ConvertedAsync(Estimate estimate, Invoice invoice, CancellationToken cancellationToken = default)
        => Sync(estimate);

    private static Task Sync(Estimate estimate)
    {
        OpportunityQuoteService.SyncLater(estimate?.OpportunityId);

        return Task.CompletedTask;
    }
}
