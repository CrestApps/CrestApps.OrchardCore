using CrestApps.OrchardCore.AI.Agent.DataPipelines;
using CrestApps.OrchardCore.AI.Agent.Indexing;
using CrestApps.OrchardCore.AI.Agent.Queries;
using CrestApps.OrchardCore.AI.Agent.Search;
using CrestApps.OrchardCore.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Search Agent while the Indexing feature is on. The tools for site search, saved queries and data pipeline
/// step types join when their features are on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Indexing)]
public sealed class SearchAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "search-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SearchAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SearchAgentStartup(IStringLocalizer<SearchAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Search Agent"];
            agent.Description = S["Works with the site's search: lists, reads, creates, changes and deletes search index profiles, refreshes or rebuilds indexes, runs a search the way visitors do, lists and runs saved queries, and lists the step types data pipelines can use. Hand it any job about search indexes, search results, Lucene or Elasticsearch indexes, saved queries or data pipeline step types. Pass the index or query name, the search terms or query parameters, and the content types the user gave."];
            agent.Instructions = """
                You work with the site's search indexes, saved queries and data pipeline step types.
                - Find an index with listIndexProfiles and read it with getIndexProfile before you search, change, refresh or delete it.
                - When search results are stale, use synchronizeIndexProfile. Use rebuildIndexProfile only when the index structure changed; search returns partial results until it finishes.
                - A new index's name, provider and type can't be changed later, so take them from the job. Before you delete an index, check with listQueries that no saved query uses it.
                - Use searchIndex to see what visitors find for a term, and runQuery to run a saved query found with listQueries.
                - listDataPipelineStepTypes only lists the step types and their ports; it doesn't build or run a pipeline.
                """;

            agent.AddTools(
                ListIndexProfilesTool.TheName,
                GetIndexProfileTool.TheName,
                SaveIndexProfileTool.TheName,
                SynchronizeIndexProfileTool.TheName,
                RebuildIndexProfileTool.TheName,
                DeleteIndexProfileTool.TheName,
                SearchIndexTool.TheName,
                ListQueriesTool.TheName,
                RunQueryTool.TheName,
                ListDataPipelineStepTypesTool.TheName);
        });
    }
}
