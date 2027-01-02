using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Grants everything a current agreement has, and takes it back from one that is not current.
/// </summary>
public sealed class SubscriptionEntitlementRunner
{
    private readonly IEnumerable<ISubscriptionEntitlementApplier> _appliers;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionEntitlementRunner"/> class.
    /// </summary>
    /// <param name="appliers">What can grant each kind of entitlement.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public SubscriptionEntitlementRunner(
        IEnumerable<ISubscriptionEntitlementApplier> appliers,
        IClock clock,
        ILogger<SubscriptionEntitlementRunner> logger)
    {
        _appliers = appliers;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Grants or takes back every entitlement of an agreement. One that fails doesn't stop the others.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="removed">What a change of plan took from it.</param>
    /// <returns>The kinds that failed.</returns>
    public async Task<IReadOnlyList<string>> RunAsync(Subscription subscription, IEnumerable<SubscriptionEntitlement> removed = null)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        var failed = new List<string>();
        var isCurrent = subscription.IsCurrent(_clock.UtcNow);

        // What is lost goes first: the new plan can grant the same thing in another way.
        var work = (removed ?? [])
            .Select(entitlement => (Entitlement: entitlement, IsGranted: false))
            .Concat(subscription.Entitlements.Select(entitlement => (Entitlement: entitlement, IsGranted: isCurrent)))
            .ToArray();

        foreach (var (entitlement, isGranted) in work)
        {
            // The feature that understands a kind may be off. That is a choice, not an error.
            if (_appliers.FirstOrDefault(applier => string.Equals(applier.Kind, entitlement.Kind, StringComparison.OrdinalIgnoreCase)) is not { } applier)
            {
                continue;
            }

            var context = new SubscriptionEntitlementContext(subscription, entitlement);

            try
            {
                await (isGranted ? applier.ApplyAsync(context) : applier.RevokeAsync(context));
            }
            catch (Exception exception)
            {
                failed.Add(entitlement.Kind);
                _logger.LogError(
                    exception,
                    "Failed to {Action} the '{Kind}' entitlement for subscription '{SubscriptionId}'.",
                    isGranted ? "apply" : "revoke",
                    entitlement.Kind,
                    subscription.ItemId);
            }
        }

        return failed;
    }
}
