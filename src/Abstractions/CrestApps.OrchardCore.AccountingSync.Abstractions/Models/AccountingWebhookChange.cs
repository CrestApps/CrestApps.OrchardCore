namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// A change an accounting webhook reports.
/// </summary>
/// <param name="Kind">What changed (<see cref="AccountingSyncConstants.ChangeKinds"/>).</param>
/// <param name="ExternalId">The id of the changed record at the package.</param>
/// <param name="ChangeId">What tells this change from another change of the record, such as the time it happened.</param>
public sealed record AccountingWebhookChange(string Kind, string ExternalId, string ChangeId)
{
    /// <summary>
    /// Gets when the package says the change happened, in UTC, or <see langword="null"/> when its webhook does not say.
    /// The webhook endpoint hands it to the provider webhook inbox, which refuses a replayed webhook older than its
    /// freshness window.
    /// </summary>
    public DateTime? OccurredUtc { get; init; }
}
