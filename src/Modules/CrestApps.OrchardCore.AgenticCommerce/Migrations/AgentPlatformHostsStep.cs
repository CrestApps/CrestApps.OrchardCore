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
/// Indexes the agent platforms saved before the index kept the host of their profile again, so
/// <see cref="IAgentPlatformStore.FindByProfileHostAsync"/> finds them in the index.
/// </summary>
internal sealed class AgentPlatformHostsStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "AgenticCommerce.PlatformHosts";

    private readonly ISession _session;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentPlatformHostsStep"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="logger">The logger a platform that can't be indexed again is logged to.</param>
    public AgentPlatformHostsStep(ISession session, ILogger<AgentPlatformHostsStep> logger)
    {
        _session = session;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <summary>
    /// Gets how many platforms one run visits.
    /// </summary>
    internal int BatchSize { get; init; } = CatalogIndexBackfill.DefaultBatchSize;

    /// <inheritdoc/>
    public Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
        => CatalogIndexBackfill.RunBatchAsync<AgentPlatform, AgentPlatformIndex>(
            _session,
            AgenticCommerceStorage.CollectionName,
            context,
            platform => AgentPlatformAddress.GetHost(platform.ProfileUrl) is not null,
            _logger,
            index => index.ProfileUrl != null && index.ProfileHost == null,
            BatchSize,
            cancellationToken: cancellationToken);
}
