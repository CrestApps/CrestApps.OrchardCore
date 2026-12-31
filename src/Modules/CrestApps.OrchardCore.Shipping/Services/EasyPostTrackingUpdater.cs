using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Core.Signatures;
using CrestApps.OrchardCore.Webhooks.Models;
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
    private const int MaxEvents = 50;
    private const string SignaturePrefix = "hmac-sha256-hex=";

    // EasyPost signs the body with HMAC-SHA256, sent as "hmac-sha256-hex=<lowercase hex>".
    private static readonly HmacWebhookSignatureValidator _signature = new("easypost-hmac-sha256-hex", HashAlgorithmName.SHA256, WebhookSignatureEncoding.Hex, SignaturePrefix);

    private readonly IShipmentStore _shipments;
    private readonly IShipmentService _shipmentService;
    private readonly IClock _clock;
    private readonly ISession _session;
    private readonly IDistributedLock _distributedLock;

    /// <summary>
    /// Initializes a new instance of the <see cref="EasyPostTrackingUpdater"/> class.
    /// </summary>
    /// <param name="shipments">The shipments.</param>
    /// <param name="shipmentService">The service that delivers them.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="session">The session an update is committed with.</param>
    /// <param name="distributedLock">The lock a shipment's label is bought under.</param>
    public EasyPostTrackingUpdater(
        IShipmentStore shipments,
        IShipmentService shipmentService,
        IClock clock,
        ISession session,
        IDistributedLock distributedLock)
    {
        _shipments = shipments;
        _shipmentService = shipmentService;
        _clock = clock;
        _session = session;
        _distributedLock = distributedLock;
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
    /// Applies a tracker update and commits it.
    /// </summary>
    /// <remarks>
    /// EasyPost sends the first update as soon as it sells a label, and the label's tracking number is saved before its
    /// shipment is shipped. The update waits for that under the label's lock, so neither overwrites the other.
    /// </remarks>
    /// <param name="update">The update.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when the shipment is still being shipped and the update has to be sent again.</returns>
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
        }

        return true;
    }

    /// <summary>
    /// Applies a tracker update. Returns whether a shipment was found for it.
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

        var delivered = status == "delivered";

        // A parcel that arrived has left, though nobody marked its shipment shipped, such as one whose shipping failed after
        // its label was bought. No later update would tell that it arrived.
        if (delivered && shipment.Status == ShipmentStatus.Pending)
        {
            await _shipmentService.ShipAsync(shipment, details: null, cancellationToken);
        }

        // Delivered moves the shipment on, which saves it; anything else just records where it is.
        if (delivered && shipment.Status == ShipmentStatus.Shipped)
        {
            await _shipmentService.DeliverAsync(shipment, cancellationToken);
        }
        else
        {
            await _shipments.UpdateAsync(shipment, cancellationToken);
        }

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
