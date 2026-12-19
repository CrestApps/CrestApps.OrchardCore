using System.Globalization;

namespace CrestApps.OrchardCore.AccountingSync.Core.Providers;

/// <summary>
/// Reads the time of a change in an accounting package's webhook.
/// </summary>
public static class AccountingWebhookTimes
{
    /// <summary>
    /// Reads an ISO 8601 time, such as QuickBooks Online's <c>lastUpdated</c> or Xero's <c>eventDateUtc</c>, as UTC; a
    /// time without an offset is taken as UTC.
    /// </summary>
    /// <param name="value">The time as the webhook writes it.</param>
    /// <returns>The time in UTC, or <see langword="null"/> when there is none or it cannot be read.</returns>
    public static DateTime? Parse(string value)
        => !string.IsNullOrWhiteSpace(value)
            && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time)
            ? time.UtcDateTime
            : null;
}
