using CrestApps.OrchardCore.Shipping.Models;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Shipping.Services;

/// <summary>
/// Saves what was done to a shipment before anyone is told that it was done.
/// </summary>
public sealed class ShipmentSaver
{
    private readonly ISession _session;
    private readonly IStore _store;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShipmentSaver"/> class.
    /// </summary>
    /// <param name="session">The session the shipment was changed in.</param>
    /// <param name="store">The store, for what is saved after the session's commit failed.</param>
    /// <param name="logger">The logger.</param>
    public ShipmentSaver(
        ISession session,
        IStore store,
        ILogger<ShipmentSaver> logger)
    {
        _session = session;
        _store = store;
        _logger = logger;
    }

    /// <summary>
    /// Gets whether a commit of the session failed. YesSql cancels such a session, which then drops every save without a word.
    /// </summary>
    public bool SessionClosed { get; private set; }

    /// <summary>
    /// Says that a commit of the session failed.
    /// </summary>
    public void CloseSession()
        => SessionClosed = true;

    /// <summary>
    /// Commits the session. A request that was aborted doesn't stop it: the buyer may have been emailed already.
    /// </summary>
    /// <param name="shipment">The shipment, as it was changed.</param>
    /// <returns><see langword="false"/> when the shipment or its order changed at the same moment, so nothing was saved.</returns>
    public async Task<bool> TrySaveAsync(Shipment shipment)
    {
        try
        {
            await _session.SaveChangesAsync(CancellationToken.None);

            return true;
        }
        catch (ConcurrencyException)
        {
            CloseSession();
            await KeepShippedEmailAsync(shipment);

            return false;
        }
    }

    /// <summary>
    /// Removes a shipment and commits it.
    /// </summary>
    /// <param name="shipmentService">The service that removes it.</param>
    /// <param name="shipment">The shipment.</param>
    /// <param name="withLabel">Whether a label that was paid for may be lost with it.</param>
    /// <returns>The result, or <see langword="null"/> when the shipment or its order changed at the same moment, so nothing was
    /// saved.</returns>
    public async Task<ShipmentResult> TryDeleteAsync(IShipmentService shipmentService, Shipment shipment, bool withLabel = false)
    {
        ArgumentNullException.ThrowIfNull(shipmentService);

        try
        {
            var result = await shipmentService.DeleteAsync(shipment, withLabel, CancellationToken.None);

            if (result.Succeeded)
            {
                await _session.SaveChangesAsync(CancellationToken.None);
            }

            return result;
        }
        catch (ConcurrencyException)
        {
            CloseSession();

            return null;
        }
    }

    /// <summary>
    /// Remembers that the buyer was emailed, and which tracking number, on a shipment whose shipping wasn't saved, so they
    /// aren't told again when it is shipped after all.
    /// </summary>
    /// <param name="shipment">The shipment, as it was changed, or <see langword="null"/>.</param>
    /// <returns>A task that completes when it was saved, or couldn't be and was logged.</returns>
    public async Task KeepShippedEmailAsync(Shipment shipment)
    {
        if (shipment?.ShippedEmailSentUtc is not { } sentUtc)
        {
            return;
        }

        try
        {
            // In a session of its own: YesSql cancels a session whose commit failed, which then drops every save without a word.
            await using var session = _store.CreateSession();
            var shipments = new ShipmentStore(session);

            if (await shipments.FindByIdAsync(shipment.ItemId, CancellationToken.None) is { } stored && stored.ShippedEmailSentUtc != sentUtc)
            {
                stored.ShippedEmailSentUtc = sentUtc;
                stored.ShippedEmailTrackingNumber = shipment.ShippedEmailTrackingNumber;

                await shipments.UpdateAsync(stored, CancellationToken.None);
                await session.SaveChangesAsync(CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The buyer was emailed that shipment '{ShipmentId}' left, but that couldn't be saved on the shipment.", shipment.ItemId);
        }
    }
}
