using CrestApps.OrchardCore.Fulfillment.Core.Models;
using CrestApps.OrchardCore.Fulfillment.Services;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Fulfillment.Core.Services;

// What becomes of a request's shipment once the partner answered. The outcome is saved first, so a shipment that staff change or
// remove at this moment doesn't take it along.
public sealed partial class FulfillmentSender
{
    // Notes on the shipment that the partner has it. It is read again: the copy from before the partner was called would write
    // over what staff did meanwhile, and YesSql doesn't check the version of a copy that was read before a commit.
    private async Task<FulfillmentRequest> NoteSentAsync(FulfillmentRequest sent, Shipment shipment, IFulfillmentProvider provider)
    {
        try
        {
            if (sent is not null && await _shipmentStore.FindByIdAsync(shipment.ItemId, CancellationToken.None) is { } current)
            {
                current.Note = string.IsNullOrEmpty(sent.ExternalOrderId)
                    ? $"Sent to {provider.DisplayName.Value}"
                    : $"Sent to {provider.DisplayName.Value}, order {sent.ExternalOrderId}";
                current.ModifiedUtc = _clock.UtcNow;

                await _shipmentStore.UpdateAsync(current, CancellationToken.None);
                await _store.CommitAsync(CancellationToken.None);
            }
        }
        catch (ConcurrencyException)
        {
            _sessionUnusable = true;
        }

        return sent;
    }

    // Frees the units of a settled request the partner certainly has no order for.
    private async Task<FulfillmentRequest> ReleaseAsync(FulfillmentRequest settled, Shipment shipment)
    {
        try
        {
            if (settled is null)
            {
                return null;
            }

            var released = await _shipments.DeleteAsync(shipment, withLabel: false, CancellationToken.None);

            if (released.Succeeded)
            {
                settled.ShipmentId = null;
                await _store.UpdateAsync(settled, CancellationToken.None);
                await _store.CommitAsync(CancellationToken.None);
            }
            else if (_logger.IsEnabled(LogLevel.Warning))
            {
                // Shipped by hand, or given a label that was paid for: it stays, and so does the link to it.
                _logger.LogWarning("The shipment '{ShipmentId}' of order '{OrderNumber}' could not be released: {Error}.", shipment.ItemId, settled.OrderNumber, released.Error);
            }
        }
        catch (ConcurrencyException)
        {
            _sessionUnusable = true;
            settled.ShipmentId = shipment.ItemId;
        }

        return settled;
    }
}
