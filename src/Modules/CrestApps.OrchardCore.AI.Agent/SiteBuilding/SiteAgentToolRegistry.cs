using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.SiteBuilding;

/// <summary>
/// Adds what the site really has to the answers of the agents that change pages. An agent reports what it meant to do, and the
/// assistant that leads it has nothing else to go by when it tells the person that the site is done.
/// </summary>
internal sealed class SiteAgentToolRegistry : IToolRegistry
{
    private readonly IToolRegistry _inner;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteAgentToolRegistry"/> class.
    /// </summary>
    /// <param name="inner">The registry that knows the tools and agents.</param>
    public SiteAgentToolRegistry(IToolRegistry inner)
    {
        _inner = inner;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ToolRegistryEntry>> GetAllAsync(AICompletionContext context, CancellationToken cancellationToken = default)
        => AddReports(context, await _inner.GetAllAsync(context, cancellationToken));

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ToolRegistryEntry>> SearchAsync(string query, int topK, AICompletionContext context, CancellationToken cancellationToken = default)
        => AddReports(context, await _inner.SearchAsync(query, topK, context, cancellationToken));

    private static IReadOnlyList<ToolRegistryEntry> AddReports(AICompletionContext context, IReadOnlyList<ToolRegistryEntry> entries)
    {
        if (!SiteBuilderAgents.CanBuildSite(context?.AgentNames))
        {
            return entries;
        }

        foreach (var entry in entries.Where(entry => entry.Source == ToolRegistryEntrySource.Agent && SiteBuilderAgents.ChangesPages(entry.Name) && entry.CreateAsync is not null))
        {
            var createAsync = entry.CreateAsync;

            entry.CreateAsync = async services => await createAsync(services) is var tool && tool is AIFunction function and not SiteAgentFunction
                ? new SiteAgentFunction(function)
                : tool;
        }

        return entries;
    }
}
