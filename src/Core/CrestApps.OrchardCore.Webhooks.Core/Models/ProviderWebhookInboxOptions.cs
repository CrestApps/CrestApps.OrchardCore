namespace CrestApps.OrchardCore.Webhooks.Core.Models;

/// <summary>
/// Configures the provider webhook inbox.
/// </summary>
public sealed class ProviderWebhookInboxOptions
{
    /// <summary>
    /// Gets or sets how many days a completed delivery is kept as an idempotency tombstone. The inbox never keeps one
    /// for less than its own redelivery window, so a value below it, or zero, keeps that window.
    /// </summary>
    public double RetentionDays { get; set; }

    /// <summary>
    /// Gets or sets how many hours old a delivery that carries the time of its event may be and still be accepted. Zero
    /// or less keeps the default of <see cref="DefaultMaxDeliveryAgeHours"/>. The window never reaches past the
    /// idempotency tombstones, so a replay that is still fresh is always caught as a duplicate.
    /// </summary>
    public double MaxDeliveryAgeHours { get; set; }

    /// <summary>
    /// Gets or sets how many minutes ahead of the inbox's clock a delivery's event time may be, for the provider's clock
    /// drift. Zero or less keeps the default of <see cref="DefaultMaxClockSkewMinutes"/>.
    /// </summary>
    public double MaxClockSkewMinutes { get; set; }

    /// <summary>
    /// The default freshness window of a delivery, in hours: three days, well within the seven days tombstones are kept
    /// and longer than the providers keep retrying a delivery.
    /// </summary>
    public const double DefaultMaxDeliveryAgeHours = 72;

    /// <summary>
    /// The default clock skew allowed for a delivery's event time, in minutes.
    /// </summary>
    public const double DefaultMaxClockSkewMinutes = 5;
}
