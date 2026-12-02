using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.OrchardCore.AI.Services;

namespace CrestApps.OrchardCore.AI.Handlers;

/// <summary>
/// Gives a feature agent every one of its tools on every request. An agent carries at most 20 tools and its
/// instructions are written for all of them; without this, the orchestrator could keep only the tools whose words best
/// match the job and drop the one that does it.
/// </summary>
internal sealed class FeatureAIAgentToolScopeHandler : IOrchestrationContextBuilderHandler
{
    /// <inheritdoc/>
    public Task BuildingAsync(OrchestrationContextBuildingContext context, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task BuiltAsync(OrchestrationContextBuiltContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Resource is AIProfile profile &&
            profile.Type == AIProfileType.Agent &&
            profile.ItemId?.StartsWith(FeatureAIAgentProvider.ItemIdPrefix, StringComparison.Ordinal) == true &&
            !context.OrchestrationContext.DisableTools &&
            profile.TryGet<FunctionInvocationMetadata>(out var metadata) &&
            metadata.Names is { Length: > 0 })
        {
            context.OrchestrationContext.MustIncludeTools.AddRange(metadata.Names);
        }

        return Task.CompletedTask;
    }
}
