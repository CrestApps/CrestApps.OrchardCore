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
    private const int MaxAttempts = 3;

    private readonly IShipmentStore _shipments;
    private readonly IShipmentService _shipmentService;
    private readonly ISession _session;
    private readonly IStore _store;
    private readonly ShipmentSaver _saver;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShipmentLabelRecorder"/> class.
    /// </summary>
    /// <param name="shipments">The shipments.</param>
    /// <param name="shipmentService">The service that ships them.</param>
    /// <param name="session">The session each step is committed with.</param>
    /// <param name="store">The store, for what is saved after the session's commit failed.</param>
    /// <param name="saver">Keeps what the buyer was told when the shipping fails.</param>
    /// <param name="logger">The logger.</param>
    public ShipmentLabelRecorder(
        IShipmentStore shipments,
        IShipmentService shipmentService,
        ISession session,
        IStore store,
        ShipmentSaver saver,
        ILogger<ShipmentLabelRecorder> logger)
    {
        _shipments = shipments;
        _shipmentService = shipmentService;
        _session = session;
        _store = store;
        _saver = saver;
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

        // The carrier took seconds to sell the label. The shipment is let go of and read again, so what someone changed on it
        // meanwhile is kept.
        _session.Detach(shipment, ShippingConstants.CollectionName);

        return await SaveAsync(shipment.ItemId, label) ?? await ShipAsync(shipment.ItemId, label);
    }

    // Returns the outcome when the shipment can't be shipped after it, or null when it can.
    private async Task<ShipmentLabelOutcome?> SaveAsync(string shipmentId, CarrierLabel label)
    {
        try
        {
            try
            {
                return await SaveAsync(_shipments, _session, shipmentId, label);
            }
            catch (ConcurrencyException)
            {
                // Someone changed the shipment between the read and the commit. YesSql cancels a session whose commit failed,
                // which then drops every save without a word, so the label is saved in one of its own, and the shipment is
                // left to be marked shipped by hand.
                _saver.CloseSession();

                return await SaveInOwnSessionAsync(shipmentId, label) ?? ShipmentLabelOutcome.NotShipped;
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The label of shipment '{ShipmentId}' was bought, tracking number '{TrackingNumber}', but it couldn't be saved on the shipment.", shipmentId, label.TrackingNumber);

            await _session.ResetAsync();
            _saver.CloseSession();

            return ShipmentLabelOutcome.NotSaved;
        }
    }

    private async Task<ShipmentLabelOutcome?> SaveInOwnSessionAsync(string shipmentId, CarrierLabel label)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var session = _store.CreateSession();

            try
            {
                return await SaveAsync(new ShipmentStore(session), session, shipmentId, label);
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts)
            {
                _logger.LogWarning("Shipment '{ShipmentId}' changed again while its label was being saved; trying again.", shipmentId);
            }
        }
    }

    private async Task<ShipmentLabelOutcome?> SaveAsync(IShipmentStore shipments, ISession session, string shipmentId, CarrierLabel label)
    {
        if (await shipments.FindByIdAsync(shipmentId, CancellationToken.None) is not { } shipment)
        {
            LogRemoved(shipmentId, label);

            return ShipmentLabelOutcome.NotSaved;
        }

        var waiting = shipment.Status == ShipmentStatus.Pending;

        shipment.LabelUrl = label.LabelUrl;
        shipment.LabelCost = label.Amount;
        shipment.LabelCurrency = label.Currency;

        // One that left meanwhile keeps its tracking: that is the parcel the buyer was told about.
        if (waiting)
        {
            // Only a web link is shown to the buyer.
            shipment.SetTracking(label.Carrier, label.TrackingNumber, Uri.TryCreate(label.TrackingUrl, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" ? label.TrackingUrl : null);
        }

        await shipments.UpdateAsync(shipment, CancellationToken.None);
        await session.SaveChangesAsync(CancellationToken.None);

        if (waiting)
        {
            return null;
        }

        _logger.LogWarning("The label of shipment '{ShipmentId}' was bought, tracking number '{TrackingNumber}', but the shipment had left meanwhile.", shipmentId, label.TrackingNumber);

        return ShipmentLabelOutcome.AlreadyLeft;
    }

    private async Task<ShipmentLabelOutcome> ShipAsync(string shipmentId, CarrierLabel label)
    {
        Shipment shipment = null;

        try
        {
            // Read again: the commit detached the copy the label was saved with, and saving that one would add a shipment.
            shipment = await _shipments.FindByIdAsync(shipmentId, CancellationToken.None);

            if (shipment is null)
            {
                LogRemoved(shipmentId, label);

                return ShipmentLabelOutcome.NotSaved;
            }

            if (shipment.Status != ShipmentStatus.Pending)
            {
                return ShipmentLabelOutcome.AlreadyLeft;
            }

            var result = await _shipmentService.ShipAsync(shipment, new ShipmentDetails(label.Carrier, label.TrackingNumber, label.TrackingUrl, shipment.Note), CancellationToken.None);

            if (!result.Succeeded)
            {
                _logger.LogWarning("The label of shipment '{ShipmentId}' was bought, but the shipment couldn't be marked shipped: {Error}.", shipmentId, result.Error);

                return ShipmentLabelOutcome.NotShipped;
            }

            await _session.SaveChangesAsync(CancellationToken.None);

            return ShipmentLabelOutcome.Shipped;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The label of shipment '{ShipmentId}' was bought, but marking the shipment shipped stopped with an error.", shipmentId);

            // Nothing a handler changed before the error is kept; the label was committed before it. It may have been the commit
            // that failed.
            await _session.ResetAsync();
            _saver.CloseSession();
            await _saver.KeepShippedEmailAsync(shipment);

            return ShipmentLabelOutcome.NotShipped;
        }
    }

    private void LogRemoved(string shipmentId, CarrierLabel label)
        => _logger.LogError("The label of shipment '{ShipmentId}' was bought, tracking number '{TrackingNumber}', but the shipment was removed meanwhile.", shipmentId, label.TrackingNumber);
}
