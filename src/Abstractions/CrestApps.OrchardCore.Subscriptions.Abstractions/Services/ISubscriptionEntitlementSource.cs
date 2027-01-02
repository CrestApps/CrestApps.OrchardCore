using CrestApps.OrchardCore.Subscriptions.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Says what a plan grants. A module that adds its own part to plans implements this to have the part copied onto the
/// agreement of everybody who buys the plan, and an <see cref="ISubscriptionEntitlementApplier"/> to grant it.
/// </summary>
public interface ISubscriptionEntitlementSource
{
    /// <summary>
    /// Gets the kind of entitlement this reads. A change of plan replaces every entitlement of a kind that has a source, and
    /// keeps the others, such as the site that was made for the subscriber.
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// Reads what a plan grants. The plan is the version that was bought, so what somebody edits afterwards changes no
    /// agreement that exists.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What it grants, empty when it has nothing of this kind.</returns>
    Task<IReadOnlyList<SubscriptionEntitlement>> ReadAsync(ContentItem plan, CancellationToken cancellationToken = default);
}
