using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// An agreement whose change of plan has to go on: the payment provider's answer was never recorded, or the paid period
/// ends. It is queued in the unit of work that records the change, so a stopped process doesn't lose it.
/// </summary>
public sealed class SubscriptionPlanChangeWork : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// Gets or sets the agreement.
    /// </summary>
    public string SubscriptionId { get; set; }

    /// <inheritdoc/>
    public LeasedWorkItemStatus Status { get; set; }

    /// <inheritdoc/>
    public string OwnerToken { get; set; }

    /// <inheritdoc/>
    public long FenceToken { get; set; }

    /// <inheritdoc/>
    public int AttemptCount { get; set; }

    /// <inheritdoc/>
    public DateTime NextAttemptUtc { get; set; }

    /// <inheritdoc/>
    public string LastError { get; set; }
}
