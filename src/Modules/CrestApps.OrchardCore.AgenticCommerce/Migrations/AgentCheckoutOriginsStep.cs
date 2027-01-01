using CrestApps.OrchardCore.AgenticCommerce.Core;
using CrestApps.OrchardCore.AgenticCommerce.Core.Indexes;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.AgenticCommerce.Migrations;

/// <summary>
/// Indexes the open checkouts of unregistered platforms saved before the index kept the origin of their platform again, so
/// <see cref="IAgentCheckoutStore.CountOpenFromSameOriginAsync"/> counts them in the index. It never counts ended ones.
/// </summary>
internal sealed class AgentCheckoutOriginsStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "AgenticCommerce.CheckoutOrigins";

    private readonly ISession _session;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentCheckoutOriginsStep"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="logger">The logger a checkout that can't be indexed again is logged to.</param>
    public AgentCheckoutOriginsStep(ISession session, ILogger<AgentCheckoutOriginsStep> logger)
    {
        _session = session;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <summary>
    /// Gets how many checkouts one run visits.
    /// </summary>
    internal int BatchSize { get; init; } = CatalogIndexBackfill.DefaultBatchSize;

    /// <inheritdoc/>
    public Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
        => CatalogIndexBackfill.RunBatchAsync<AgentCheckout, AgentCheckoutIndex>(
            _session,
            AgenticCommerceStorage.CollectionName,
            context,
            checkout => AgentPlatformAddress.GetOriginKey(checkout.GetProperty(AgentCheckout.ProfileUrlProperty)) is not null,
            _logger,
            index => index.PlatformOrigin == null && !index.IsTerminal && index.PlatformId.StartsWith(AgentPlatform.UnregisteredIdPrefix),
            BatchSize,
            cancellationToken: cancellationToken);
}
