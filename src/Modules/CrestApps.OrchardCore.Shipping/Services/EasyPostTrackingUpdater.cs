using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Core.Signatures;
using CrestApps.OrchardCore.Webhooks.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Shipping.Services;

/// <summary>
/// Applies EasyPost's tracking updates to the shipment sent with the tracking number: where the parcel has been, and
/// delivered when it arrived.
/// </summary>
public sealed class EasyPostTrackingUpdater
{
    /// <summary>
    /// What <see cref="Shipment.TrackingStatus"/> says once the carrier delivered the parcel.
    /// </summary>
    public const string DeliveredStatus = "Delivered";

    private const int MaxEvents = 50;
    private const string PreTransitStatus = "Pre transit";
    private const string SignaturePrefix = "hmac-sha256-hex=";

    // EasyPost signs the body with HMAC-SHA256, sent as "hmac-sha256-hex=<lowercase hex>".
    private static readonly HmacWebhookSignatureValidator _signature = new("easypost-hmac-sha256-hex", HashAlgorithmName.SHA256, WebhookSignatureEncoding.Hex, SignaturePrefix);

    private readonly IShipmentStore _shipments;
    private readonly IShipmentService _shipmentService;
    private readonly IClock _clock;
    private readonly ISession _session;
    private readonly IDistributedLock _distributedLock;
    private readonly ShipmentSaver _saver;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="EasyPostTrackingUpdater"/> class.
    /// </summary>
    /// <param name="shipments">The shipments.</param>
    /// <param name="shipmentService">The service that delivers them.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="session">The session an update is committed with.</param>
    /// <param name="distributedLock">The lock a shipment's label is bought under.</param>
    /// <param name="saver">Saves the shipments that were delivered.</param>
    /// <param name="logger">The logger.</param>
    public EasyPostTrackingUpdater(
        IShipmentStore shipments,
        IShipmentService shipmentService,
        IClock clock,
        ISession session,
        IDistributedLock distributedLock,
        ShipmentSaver saver,
        ILogger<EasyPostTrackingUpdater> logger)
    {
        _shipments = shipments;
        _shipmentService = shipmentService;
        _clock = clock;
        _session = session;
        _distributedLock = distributedLock;
        _saver = saver;
        _logger = logger;
    }

    /// <summary>
    /// Returns whether the update was signed with the webhook secret, as EasyPost signs them.
    /// </summary>
    public static bool IsSigned(string body, string signature, string secret)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(signature))
        {
            return false;
        }

        // EasyPost normalizes the secret (NFKD) before keying the HMAC.
        return _signature.IsValid(new WebhookSignatureValidationContext
        {
            Secret = secret.Normalize(NormalizationForm.FormKD),
            Signature = signature,
            SignedContent = body ?? string.Empty,
        });
    }

    /// <summary>
    /// Applies a tracker update and commits it, then delivers a shipment whose parcel arrived.
    /// </summary>
    /// <remarks>
    /// EasyPost sends the first update as soon as it sells a label, and the label's tracking number is saved before its
    /// shipment is shipped. The update waits for that under the label's lock, so neither overwrites the other.
    /// </remarks>
    /// <param name="update">The update.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when the shipment is still being shipped, or couldn't be delivered, and the update has to be sent
    /// again.</returns>
    public async Task<bool> TryApplyAndSaveAsync(JsonObject update, CancellationToken cancellationToken = default)
    {
        if (GetTrackingNumber(update) is not { } trackingNumber || await _shipments.FindByTrackingNumberAsync(trackingNumber, cancellationToken) is not { } shipment)
        {
            return true;
        }

        var (locker, locked) = await ShipmentLabels.TryLockAsync(_distributedLock, shipment.ItemId);

        if (!locked)
        {
            return false;
        }

        await using (locker)
        {
            // Let go of, so it is read again as it is inside the lock.
            _session.Detach(shipment, ShippingConstants.CollectionName);

            if (await ApplyAsync(update, cancellationToken))
            {
                await _session.SaveChangesAsync(cancellationToken);
            }

            return await TryDeliverAsync(trackingNumber);
        }
    }

    // Delivers a shipment whose parcel arrived. One nobody marked shipped, such as one whose shipping failed after its label was
    // bought, has left too, so it is shipped first: no later update would tell that it arrived. Each step is saved on its own, so
    // the update sent again after one failed doesn't ship the shipment, and tell everyone, a second time.
    private async Task<bool> TryDeliverAsync(string trackingNumber)
        => await TryMoveAsync(trackingNumber, ShipmentStatus.Pending, ShipAsync) &&
            await TryMoveAsync(trackingNumber, ShipmentStatus.Shipped, shipment => _shipmentService.DeliverAsync(shipment, CancellationToken.None));

    // It left when the carrier first had it, not when it arrived.
    private async Task<ShipmentResult> ShipAsync(Shipment shipment)
    {
        var result = await _shipmentService.ShipAsync(shipment, details: null, CancellationToken.None);

        if (result.Succeeded && shipment.TrackingEvents.Where(entry => entry.Status != PreTransitStatus).MinBy(entry => entry.Utc) is { } first)
        {
            shipment.ShippedUtc = first.Utc;
        }

        return result;
    }

    // The tracking is saved already, so a shipment handler that fails doesn't lose what the carrier said. Nothing here stops for an
    // aborted request: the buyer may be emailed.
    private async Task<bool> TryMoveAsync(string trackingNumber, ShipmentStatus from, Func<Shipment, Task<ShipmentResult>> move)
    {
        // Read again: a commit detaches the copy it saved.
        var shipment = await _shipments.FindByTrackingNumberAsync(trackingNumber, CancellationToken.None);

        if (shipment?.TrackingStatus != DeliveredStatus || shipment.Status != from)
        {
            return true;
        }

        try
        {
            // One that can't be moved, such as one whose order is gone, wouldn't be on another try either.
            return !(await move(shipment)).Succeeded || await _saver.TrySaveAsync(shipment);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The carrier delivered the parcel of shipment '{ShipmentId}', but marking the shipment delivered stopped with an error.", shipment.ItemId);

            await _session.ResetAsync();
            await _saver.KeepShippedEmailAsync(shipment);

            return false;
        }
    }

    /// <summary>
    /// Records what a tracker update says on its shipment. Returns whether it said anything new.
    /// </summary>
    public async Task<bool> ApplyAsync(JsonObject update, CancellationToken cancellationToken = default)
    {
        if (GetTrackingNumber(update) is not { } trackingNumber)
        {
            return false;
        }

        var tracker = (JsonObject)update["result"];
        var shipment = await _shipments.FindByTrackingNumberAsync(trackingNumber, cancellationToken);

        if (shipment is null)
        {
            return false;
        }

        var status = tracker["status"]?.GetValue<string>();
        var events = (tracker["tracking_details"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(ToEvent)
            .OfType<ShipmentTrackingEvent>()
            .OrderByDescending(entry => entry.Utc)
            .Take(MaxEvents)
            .ToList();

        // EasyPost retries and may deliver late: an update older than what the shipment already shows (an earlier one
        // arriving last) doesn't move the parcel back, and the same update sent again, with nothing newer and the same
        // status, changes nothing.
        if (shipment.TrackingEvents is { Count: > 0 } known &&
            (events.Count == 0 ||
            events[0].Utc < known.Max(entry => entry.Utc) ||
            (events[0].Utc == known.Max(entry => entry.Utc) && string.Equals(Describe(status), shipment.TrackingStatus, StringComparison.Ordinal))))
        {
            return false;
        }

        shipment.TrackingStatus = Describe(status);
        shipment.TrackingEvents = events;

        if (tracker["public_url"]?.GetValue<string>() is { Length: > 0 } url && string.IsNullOrEmpty(shipment.TrackingUrl))
        {
            shipment.TrackingUrl = url;
        }

        shipment.ModifiedUtc = _clock.UtcNow;

        await _shipments.UpdateAsync(shipment, cancellationToken);

        return true;
    }

    private static string GetTrackingNumber(JsonObject update)
        => (update?["result"] as JsonObject)?["tracking_code"]?.GetValue<string>() is { Length: > 0 } trackingNumber ? trackingNumber : null;

    // A detail with no time can't be placed in the history. Stamped with the time it arrived, it would look newer on every
    // delivery and let a replay through, so it's left out.
    private static ShipmentTrackingEvent ToEvent(JsonObject detail)
        => DateTime.TryParse(detail["datetime"]?.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc)
            ? new ShipmentTrackingEvent
            {
                Utc = utc,
                Status = Describe(detail["status"]?.GetValue<string>()),
                Message = detail["message"]?.GetValue<string>(),
                Location = string.Join(", ", new[] { detail["tracking_location"]?["city"]?.GetValue<string>(), detail["tracking_location"]?["state"]?.GetValue<string>() }.Where(part => !string.IsNullOrWhiteSpace(part))),
            }
            : null;

    // EasyPost's statuses are codes, such as "in_transit" or "out_for_delivery".
    internal static string Describe(string status)
        => string.IsNullOrEmpty(status) ? null : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(status.Replace('_', ' ').ToLowerInvariant()) is var text && text.Length > 1 ? char.ToUpperInvariant(text[0]) + text[1..].ToLowerInvariant() : text;
}
