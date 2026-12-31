using CrestApps.OrchardCore.Shipping.Models;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Shipping.Services;

/// <summary>
/// Records a label the carrier sold on its shipment, then ships the shipment, for the label page and the AI tool that
/// buys one.
/// </summary>
/// <remarks>
/// The label is paid for, so it is committed before anything else runs: whatever stops the shipping (a handler that fails,
/// an order changed at the same moment) then leaves the label on the shipment, which isn't sold a second one. Nothing here
/// stops for a request that was aborted.
/// </remarks>
public sealed class ShipmentLabelRecorder
{
    private readonly IShipmentStore _shipments;
    private readonly IShipmentService _shipmentService;
    private readonly ISession _session;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShipmentLabelRecorder"/> class.
    /// </summary>
    /// <param name="shipments">The shipments.</param>
    /// <param name="shipmentService">The service that ships them.</param>
    /// <param name="session">The session each step is committed with.</param>
    /// <param name="logger">The logger.</param>
    public ShipmentLabelRecorder(
        IShipmentStore shipments,
        IShipmentService shipmentService,
        ISession session,
        ILogger<ShipmentLabelRecorder> logger)
    {
        _shipments = shipments;
        _shipmentService = shipmentService;
        _session = session;
        _logger = logger;
    }

    /// <summary>
    /// Saves the label and its tracking on the shipment, then ships it. The caller holds the shipment's lock
    /// (<see cref="ShipmentLabels.TryLockAsync"/>) from before the label was bought.
    /// </summary>
    /// <param name="shipment">The shipment, as read inside its lock.</param>
    /// <param name="label">The label the carrier sold for it.</param>
    /// <returns>How far it got.</returns>
    public async Task<ShipmentLabelOutcome> RecordAsync(Shipment shipment, CarrierLabel label)
    {
        ArgumentNullException.ThrowIfNull(shipment);
        ArgumentNullException.ThrowIfNull(label);

        if (!await SaveAsync(shipment, label))
        {
            return ShipmentLabelOutcome.NotSaved;
        }

        return await ShipAsync(shipment.ItemId, label) ? ShipmentLabelOutcome.Shipped : ShipmentLabelOutcome.NotShipped;
    }

    private async Task<bool> SaveAsync(Shipment shipment, CarrierLabel label)
    {
        try
        {
            shipment.LabelUrl = label.LabelUrl;
            shipment.LabelCost = label.Amount;
            shipment.LabelCurrency = label.Currency;
            shipment.Carrier = label.Carrier;
            shipment.TrackingNumber = label.TrackingNumber;

            // Only a web link is shown to the buyer.
            shipment.TrackingUrl = Uri.TryCreate(label.TrackingUrl, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" ? label.TrackingUrl : null;

            await _shipments.UpdateAsync(shipment, CancellationToken.None);
            await _session.SaveChangesAsync(CancellationToken.None);

            return true;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "A label was bought for shipment '{ShipmentId}', tracking number '{TrackingNumber}', but it couldn't be saved on the shipment.", shipment.ItemId, label.TrackingNumber);

            await _session.ResetAsync();

            return false;
        }
    }

    private async Task<bool> ShipAsync(string shipmentId, CarrierLabel label)
    {
        Shipment shipment = null;

        try
        {
            // Read again: the commit detached the copy the label was saved with, and saving that one would add a shipment.
            shipment = await _shipments.FindByIdAsync(shipmentId, CancellationToken.None);

            if (shipment is null)
            {
                return false;
            }

            var result = await _shipmentService.ShipAsync(shipment, new ShipmentDetails(label.Carrier, label.TrackingNumber, label.TrackingUrl, shipment.Note), CancellationToken.None);

            if (!result.Succeeded)
            {
                _logger.LogWarning("The label of shipment '{ShipmentId}' was bought, but the shipment couldn't be marked shipped: {Error}.", shipmentId, result.Error);

                return false;
            }

            await _session.SaveChangesAsync(CancellationToken.None);

            return true;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The label of shipment '{ShipmentId}' was bought, but marking the shipment shipped stopped with an error.", shipmentId);

            // Nothing a handler changed before the error is kept; the label was committed before it. The session is reset, not
            // canceled: canceled, it would drop every later save without a word, those of the next tool call of a chat too.
            await _session.ResetAsync();
            await KeepShippedEmailAsync(shipmentId, shipment?.ShippedEmailSentUtc);

            return false;
        }
    }

    // The buyer was told that the shipment left before the error, so they aren't told again when it is shipped by hand.
    private async Task KeepShippedEmailAsync(string shipmentId, DateTime? sentUtc)
    {
        if (sentUtc is null)
        {
            return;
        }

        try
        {
            if (await _shipments.FindByIdAsync(shipmentId, CancellationToken.None) is { } stored)
            {
                stored.ShippedEmailSentUtc = sentUtc;

                await _shipments.UpdateAsync(stored, CancellationToken.None);
                await _session.SaveChangesAsync(CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The buyer was emailed that shipment '{ShipmentId}' left, but that couldn't be saved on the shipment.", shipmentId);

            await _session.ResetAsync();
        }
    }
}
