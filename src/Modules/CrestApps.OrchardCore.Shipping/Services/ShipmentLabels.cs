using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Commerce.Stores;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Shipping.Models;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Shipping.Services;

/// <summary>
/// The parts of buying a carrier label that the label page of a shipment and the shipment AI tools share: the
/// shipment's lock, the ship-from address, the parcel's weight and the carrier request.
/// </summary>
internal static class ShipmentLabels
{
    // The carrier sells the label while the lock is held, which can take a few seconds.
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Takes the lock a shipment's label is bought under. A shipment gets one label: read the shipment inside the lock,
    /// refuse one that has a label, and commit the label before letting the lock go.
    /// </summary>
    /// <param name="distributedLock">The site's lock.</param>
    /// <param name="shipmentId">The shipment.</param>
    /// <returns>The lock, and whether it was taken.</returns>
    public static Task<(ILocker Locker, bool Locked)> TryLockAsync(IDistributedLock distributedLock, string shipmentId)
    {
        ArgumentNullException.ThrowIfNull(distributedLock);

        return distributedLock.TryAcquireLockAsync("SHIPMENT_LABEL_" + shipmentId, _lockTimeout, _lockExpiration);
    }

    /// <summary>
    /// Gets a link when it is a web address (<c>http</c> or <c>https</c>), or <see langword="null"/>.
    /// </summary>
    /// <param name="link">The link.</param>
    /// <returns>The link, or <see langword="null"/>.</returns>
    public static string GetWebLink(string link)
        => Uri.TryCreate(link, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" ? link : null;

    /// <summary>
    /// Tells a chat where the label of a shipment is printed.
    /// </summary>
    /// <param name="shipment">The shipment, which has a label.</param>
    /// <returns>The sentence.</returns>
    public static string DescribeWhereToPrint(Shipment shipment)
    {
        ArgumentNullException.ThrowIfNull(shipment);

        return string.IsNullOrEmpty(shipment.LabelUrl) ? "Print it in the carrier account." : "Print it from the shipment.";
    }

    /// <summary>
    /// Gets what to ship a waiting shipment with, for a caller that may leave out what doesn't change: the tracking given or,
    /// when none is, the shipment's own. A carrier or a number given alone is joined with the other one the shipment has only
    /// when it is the shipment's own too; otherwise it is another parcel's. A label's tracking is replaced only by another
    /// tracking number.
    /// </summary>
    /// <param name="shipment">The waiting shipment.</param>
    /// <param name="carrier">The carrier given, if any.</param>
    /// <param name="trackingNumber">The tracking number given, if any.</param>
    /// <param name="trackingUrl">The tracking link given, if any.</param>
    /// <param name="note">The note given, or <see langword="null"/> to keep the shipment's.</param>
    /// <returns>The details.</returns>
    public static ShipmentDetails GetShipDetails(Shipment shipment, string carrier, string trackingNumber, string trackingUrl, string note = null)
    {
        ArgumentNullException.ThrowIfNull(shipment);

        var sameCarrier = string.IsNullOrWhiteSpace(carrier) || string.Equals(carrier.Trim(), shipment.Carrier, StringComparison.OrdinalIgnoreCase);
        var sameParcel = string.IsNullOrWhiteSpace(trackingNumber)
            ? sameCarrier || shipment.HasLabel
            : sameCarrier && string.Equals(trackingNumber.Trim(), shipment.TrackingNumber, StringComparison.OrdinalIgnoreCase);

        return sameParcel
            ? new ShipmentDetails(shipment.Carrier, shipment.TrackingNumber, trackingUrl, note ?? shipment.Note)
            : new ShipmentDetails(carrier, trackingNumber, trackingUrl, note ?? shipment.Note);
    }

    /// <summary>
    /// Gets the shipping settings' ship-from address, or the store's address when it is empty.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="settings">The shipping settings.</param>
    /// <returns>The address, or <see langword="null"/> when neither is set.</returns>
    public static async Task<Address> GetShipFromAsync(ISiteService siteService, ShippingSettings settings)
        => settings.ShipFrom ?? (await siteService.GetStoreProfileAsync()).Address;

    /// <summary>
    /// Weighs a shipment's items as the checkout weighed them, plus the box.
    /// </summary>
    /// <param name="orderRates">The service that builds an order's rate request.</param>
    /// <param name="shipment">The shipment.</param>
    /// <param name="order">Its order.</param>
    /// <param name="settings">The shipping settings.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The weight, in the settings' weight unit.</returns>
    public static async Task<decimal> WeighAsync(ShippingOrderRateService orderRates, Shipment shipment, Order order, ShippingSettings settings, CancellationToken cancellationToken)
    {
        var request = await orderRates.BuildRequestAsync(order, order.ShippingAddress, cancellationToken);
        var weight = 0m;

        foreach (var line in shipment.Lines)
        {
            var ordered = order.Lines.FirstOrDefault(entry => entry.LineId == line.LineId);
            var requested = ordered is null ? null : request.Lines.FirstOrDefault(entry => entry.ContentItemId == ordered.ContentItemId && entry.VariantId == ordered.VariantId);

            weight += (requested?.Weight ?? 0) * line.Quantity;
        }

        return Math.Round(weight + settings.PackagingWeight, 2);
    }

    /// <summary>
    /// Builds the request a carrier quotes a shipment's label for, with the parcel converted to ounces and inches.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="shipment">The shipment.</param>
    /// <param name="shipFrom">The ship-from address.</param>
    /// <param name="settings">The shipping settings.</param>
    /// <param name="weight">The parcel's weight, in the settings' weight unit.</param>
    /// <param name="length">The parcel's length, or <see langword="null"/>.</param>
    /// <param name="width">The parcel's width, or <see langword="null"/>.</param>
    /// <param name="height">The parcel's height, or <see langword="null"/>.</param>
    /// <returns>The request.</returns>
    public static CarrierShipmentRequest BuildRequest(Order order, Shipment shipment, Address shipFrom, ShippingSettings settings, decimal weight, decimal? length, decimal? width, decimal? height)
        => new()
        {
            From = shipFrom,
            To = order.ShippingAddress,
            Reference = $"{order.OrderNumber}-{shipment.Number}",
            Parcel = new CarrierParcel
            {
                WeightOunces = CarrierParcel.ToOunces(weight, settings.WeightUnit),
                LengthInches = CarrierParcel.ToInches(length, settings.WeightUnit),
                WidthInches = CarrierParcel.ToInches(width, settings.WeightUnit),
                HeightInches = CarrierParcel.ToInches(height, settings.WeightUnit),
            },
        };
}
