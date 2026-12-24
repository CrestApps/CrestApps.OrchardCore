using CrestApps.OrchardCore.Plaid.Models;

namespace CrestApps.OrchardCore.Plaid.Services;

/// <summary>
/// Reads the new transfer events when Plaid says there are some (<c>TRANSFER: TRANSFER_EVENTS_UPDATE</c>). Plaid sends
/// that webhook to the URL set for Transfer in the Plaid dashboard, which is this tenant's Plaid webhook endpoint.
/// </summary>
internal sealed class PlaidTransferWebhookHandler : IPlaidWebhookHandler
{
    private readonly PlaidTransferEventSync _sync;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaidTransferWebhookHandler"/> class.
    /// </summary>
    /// <param name="sync">The transfer event sync.</param>
    public PlaidTransferWebhookHandler(PlaidTransferEventSync sync)
    {
        _sync = sync;
    }

    /// <inheritdoc />
    public async Task HandleAsync(PlaidWebhookContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Is("TRANSFER", "TRANSFER_EVENTS_UPDATE"))
        {
            await _sync.SyncAsync(cancellationToken);
        }
    }
}
