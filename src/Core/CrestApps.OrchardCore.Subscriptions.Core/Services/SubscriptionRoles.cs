using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Users;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Says which roles a subscription may give its subscriber.
/// </summary>
public static class SubscriptionRoles
{
    /// <summary>
    /// Whether a subscription may put its subscriber in a role: never the administrator role or another system role, nor
    /// one that holds a security-critical permission, such as managing users or roles.
    /// </summary>
    /// <param name="policy">The policy that says which roles a grant may give.</param>
    /// <param name="roleName">The role.</param>
    public static async Task<bool> CanGrantAsync(IRoleGrantPolicy policy, string roleName)
    {
        ArgumentNullException.ThrowIfNull(policy);

        return await policy.IsGrantableAsync(roleName) && !await policy.IsSecurityCriticalAsync(roleName);
    }

    /// <summary>
    /// Whether a plan names roles and a subscription may give none of them, so its buyer would pay for a role they never
    /// get. A plan that names no role sells something else.
    /// </summary>
    /// <param name="policy">The policy that says which roles a grant may give.</param>
    /// <param name="plan">The plan.</param>
    public static async Task<bool> GivesNoneAsync(IRoleGrantPolicy policy, ContentItem plan)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(plan);

        if (!plan.TryGet<SubscriptionEntitlementPart>(out var part))
        {
            return false;
        }

        var namesRoles = false;

        foreach (var roleName in part.RoleNames ?? [])
        {
            if (string.IsNullOrWhiteSpace(roleName))
            {
                continue;
            }

            if (await CanGrantAsync(policy, roleName.Trim()))
            {
                return false;
            }

            namesRoles = true;
        }

        return namesRoles;
    }
}
