using CrestApps.OrchardCore.Throttling;

namespace CrestApps.OrchardCore.Core.Throttling;

/// <summary>
/// The attempt policies of a network every visitor may share, each with the policy of one shopper it stands beside
/// (<see cref="ThrottlingServiceCollectionExtensions.AddSharedNetworkAttemptPolicy"/>).
/// </summary>
internal sealed class SharedNetworkPolicyOptions
{
    /// <summary>
    /// Gets the name of the shopper's policy by the name of the shared network's.
    /// </summary>
    public IDictionary<string, string> ShopperPolicies { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Makes each shared network's policy at least as wide as its shopper's, except those a tenant configured itself.
    /// </summary>
    /// <param name="options">The policies, with the tenant's configuration applied.</param>
    /// <param name="isConfigured">Whether the tenant's configuration names a policy.</param>
    public void Apply(AttemptLimitOptions options, Func<string, bool> isConfigured)
    {
        foreach (var (name, shopperPolicyName) in ShopperPolicies)
        {
            if (isConfigured(name) ||
                !options.Policies.TryGetValue(name, out var shared) ||
                !options.Policies.TryGetValue(shopperPolicyName, out var shopper))
            {
                continue;
            }

            if (shopper.PermitLimit <= 0)
            {
                // A policy that is off limits nobody.
                shared.PermitLimit = 0;

                continue;
            }

            shared.PermitLimit = Math.Max(shared.PermitLimit, shopper.PermitLimit);
            shared.Window = shared.Window < shopper.Window ? shared.Window : shopper.Window;
        }
    }
}
