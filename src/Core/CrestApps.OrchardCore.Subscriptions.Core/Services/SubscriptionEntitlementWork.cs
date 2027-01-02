using CrestApps.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// An agreement with something that could not be granted or taken back. It is queued in the unit of work that changed the
/// agreement, and tried again until it succeeds.
/// </summary>
public sealed class SubscriptionEntitlementWork : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// Gets or sets the agreement.
    /// </summary>
    public string SubscriptionId { get; set; }

    /// <summary>
    /// Gets or sets what a change of plan took from the agreement, which the agreement itself no longer names.
    /// </summary>
    public IList<SubscriptionEntitlement> Removed { get; init; } = [];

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
