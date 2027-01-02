using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Reads the version of a plan that was bought, and what it grants.
/// </summary>
public sealed class SubscriptionPlanReader
{
    private readonly IContentManager _contentManager;
    private readonly IEnumerable<ISubscriptionEntitlementSource> _sources;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionPlanReader"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="sources">What can be granted by a plan.</param>
    /// <param name="logger">The logger.</param>
    public SubscriptionPlanReader(
        IContentManager contentManager,
        IEnumerable<ISubscriptionEntitlementSource> sources,
        ILogger<SubscriptionPlanReader> logger)
    {
        _contentManager = contentManager;
        _sources = sources;
        _logger = logger;
    }

    /// <summary>
    /// Gets the kinds of entitlement that come from a plan, which a change of plan replaces.
    /// </summary>
    /// <returns>The kinds.</returns>
    public IReadOnlySet<string> GetKinds()
        => _sources.Select(source => source.Kind).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Finds a plan as it was when it was bought.
    /// </summary>
    /// <param name="planId">The content item of the plan.</param>
    /// <param name="versionId">The version that was bought. Without it, or when it is gone, the published one counts.</param>
    /// <returns>The plan, or <see langword="null"/> when it is gone or never was a content item.</returns>
    public async Task<ContentItem> FindAsync(string planId, string versionId)
    {
        if (string.IsNullOrEmpty(planId))
        {
            return null;
        }

        try
        {
            if (!string.IsNullOrEmpty(versionId) &&
                await _contentManager.GetVersionAsync(versionId) is { } bought &&
                string.Equals(bought.ContentItemId, planId, StringComparison.Ordinal))
            {
                return bought;
            }

            return await _contentManager.GetAsync(planId);
        }
        catch (Exception exception)
        {
            // A checkout that is not for a content item, or a plan that has been removed, is not a reason to fail an
            // activation. The subscription is still real; it simply grants nothing on its own.
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug(exception, "Could not read the plan '{PlanId}' of a subscription.", planId);
            }

            return null;
        }
    }

    /// <summary>
    /// Reads what a plan grants. It is copied onto the agreement rather than read later, so an edited plan never changes
    /// what somebody bought.
    /// </summary>
    /// <param name="plan">The plan, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What it grants.</returns>
    public async Task<IReadOnlyList<SubscriptionEntitlement>> ReadEntitlementsAsync(ContentItem plan, CancellationToken cancellationToken = default)
    {
        if (plan is null)
        {
            return [];
        }

        var entitlements = new List<SubscriptionEntitlement>();

        foreach (var source in _sources)
        {
            try
            {
                entitlements.AddRange(await source.ReadAsync(plan, cancellationToken));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The customer has paid: the agreement is recorded with everything else it grants.
                _logger.LogError(exception, "What the plan '{PlanId}' grants could not be read by '{Source}'.", plan.ContentItemId, source.GetType().Name);
            }
        }

        return entitlements;
    }
}
