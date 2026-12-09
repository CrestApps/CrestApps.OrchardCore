using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.Indexing;
using CrestApps.OrchardCore.AI.Agent.Queries;
using CrestApps.OrchardCore.AI.Agent.Search;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Search Agent. It carries the tools for search indexes, site search, saved queries and data pipeline step
/// types, each while its feature is on, and is listed when any of them is.
/// </summary>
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
            agent.Description = S["Works with the site's search: lists, reads, creates, changes and deletes search index profiles and their provider settings, refreshes, resets or rebuilds indexes, runs a search the way visitors do, lists, creates, changes, deletes and runs saved queries, and runs an unsaved Lucene or Elasticsearch query. Hand it any job about search indexes, search results, Lucene or Elasticsearch indexes or saved queries. Pass the index or query name, the search terms or query parameters, and the content types the user gave."];
            agent.Instructions = """
                You work with the site's search indexes and saved queries.
                - Find an index with listIndexProfiles and read it with getIndexProfile before you search, change, refresh or delete it.
                - When search results are stale, use synchronizeIndexProfile. Use rebuildIndexProfile only when the index structure changed; search returns partial results until it finishes.
                - A new index's name, provider and type can't be changed later, so take them from the job. Before you delete an index, check with listQueries that no saved query uses it.
                - Use searchIndex to see what visitors find for a term, and runQuery to run a saved query found with listQueries. Try a Lucene or Elasticsearch query with runAdHocQuery before you save it with saveQuery.
                - To change an index's analyzer, stored fields or embedding deployment, read its editor with updateIndexProfileSettings (no changes), then send only the fields to change. resetIndexProfile restarts indexing without deleting the index.
                - A SQL query reads any table, so saveQuery needs the permission for SQL queries; deleteQuery can't be undone.
                """;

            agent.AddTools(
                ListIndexProfilesTool.TheName,
                GetIndexProfileTool.TheName,
                SaveIndexProfileTool.TheName,
                SynchronizeIndexProfileTool.TheName,
                RebuildIndexProfileTool.TheName,
                DeleteIndexProfileTool.TheName,
                SearchIndexTool.TheName,
                ResetIndexProfileTool.TheName,
                UpdateIndexProfileSettingsTool.TheName,
                ListQueriesTool.TheName,
                RunQueryTool.TheName,
                SaveQueryTool.TheName,
                DeleteQueryTool.TheName,
                RunAdHocQueryTool.TheName);
        });
    }
}
