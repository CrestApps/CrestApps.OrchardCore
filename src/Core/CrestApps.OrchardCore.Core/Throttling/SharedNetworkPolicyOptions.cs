using CrestApps.OrchardCore.Throttling;

namespace CrestApps.OrchardCore.Core.Throttling;

/// <summary>
/// The attempt policies of a network every visitor may share, each with the policy of one shopper it stands beside
/// (<see cref="ThrottlingServiceCollectionExtensions.AddSharedNetworkAttemptPolicy"/>).
/// </summary>
internal sealed class SharedNetworkPolicyOptions
{
    /// <summary>
    /// Gets the shopper's policy by the name of the shared network's, and whether they count failures, such as wrong codes,
    /// and not attempts.
    /// </summary>
    public IDictionary<string, (string PolicyName, bool CountsFailures)> ShopperPolicies { get; } = new Dictionary<string, (string PolicyName, bool CountsFailures)>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Makes sure that no shared network's policy refuses what its shopper's policy, counted for everybody there, would let
    /// through: it lets through as many over its own window, and holds them back no longer. A window made shorter for that
    /// takes its share of the attempts, so the network has no more of them an hour than registered, unless the shopper's
    /// policy has. A policy a tenant configured itself is left as it is.
    /// </summary>
    /// <param name="options">The policies, with the tenant's configuration applied.</param>
    /// <param name="isConfigured">Whether the tenant's configuration names a policy.</param>
    public void Apply(AttemptLimitOptions options, Func<string, bool> isConfigured)
    {
        foreach (var (name, (shopperPolicyName, countsFailures)) in ShopperPolicies)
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

            // The limiter blocks a key only for failures. A key that used up its attempts waits for its window to end.
            var heldBack = countsFailures && shopper.BlockDuration > TimeSpan.Zero ? shopper.BlockDuration : shopper.Window;
            double permitLimit = shared.PermitLimit;

            if (shared.Window > heldBack)
            {
                permitLimit = Math.Ceiling(permitLimit * (heldBack / shared.Window));
                shared.Window = heldBack;
            }

            // Not more than that, although one shopper can then use it up: what a store set for one network was for everybody
            // there, and a store that makes a window shorter doesn't mean to let more codes an hour be tried. It sets this
            // policy itself to allow more.
            //
            // The shopper's windows that can begin within one of the network's.
            var windows = Math.Ceiling(shared.Window / shopper.Window);

            shared.PermitLimit = (int)Math.Min(int.MaxValue, Math.Max(permitLimit, shopper.PermitLimit * windows));
        }
    }
}
