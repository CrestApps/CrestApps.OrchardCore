using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Reads the roles a plan grants from its <see cref="SubscriptionEntitlementPart"/>.
/// </summary>
public sealed class RoleSubscriptionEntitlementSource : ISubscriptionEntitlementSource
{
    /// <inheritdoc/>
    public string Kind => SubscriptionConstants.EntitlementKinds.Role;

    /// <inheritdoc/>
    public Task<IReadOnlyList<SubscriptionEntitlement>> ReadAsync(ContentItem plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        IReadOnlyList<SubscriptionEntitlement> entitlements = plan.TryGet<SubscriptionEntitlementPart>(out var part)
            ? [.. (part.RoleNames ?? [])
                .Where(roleName => !string.IsNullOrWhiteSpace(roleName))
                .Select(roleName => new SubscriptionEntitlement { Kind = SubscriptionConstants.EntitlementKinds.Role, Value = roleName.Trim() })]
            : [];

        return Task.FromResult(entitlements);
    }
}
