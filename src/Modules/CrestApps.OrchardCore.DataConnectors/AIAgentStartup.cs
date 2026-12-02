using CrestApps.OrchardCore.AI.Agents;
using CrestApps.OrchardCore.DataConnectors.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.DataConnectors;

/// <summary>
/// Adds the Data Connectors Agent while the Data Connectors and AI features are on.
/// </summary>
[Feature(DataConnectorConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "data-connectors-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Data Connectors Agent"];
            agent.Description = S["Works with the site's connections to outside systems and the connected data sets that read from them: lists, tests and deletes connections, creates or changes HTTP API, Elasticsearch and media file connections, lists the tables, views or files a connection offers, and creates, changes, previews, refreshes and deletes data sets. Hand it any job about data connections, connected data sets, importing data from an outside system, or a data set refresh that failed. Pass the connection or data set name, the connector, the address and settings, the table, view or file to read, and the refresh schedule the user gave."];
            agent.Instructions = """
                You work with data connections and the connected data sets that read from them.
                - saveDataConnection creates or changes HTTP API, Elasticsearch and media file connections only, and a connection's connector cannot be changed. No tool takes or returns a credential: after saveDataConnection creates a connection, give the link it returns where a person enters the credentials, then check the connection with testDataConnection.
                - Pick the resource of a new data set with listDataConnectionResources, and read an existing data set with getConnectedDataSet before you change it.
                - After you save a data set, check what it reads with previewConnectedDataSet. refreshConnectedDataSet works only on imported data sets and runs in the background.
                - To explain a failed refresh, read the data set's latest refresh runs with getConnectedDataSet and test its connection with testDataConnection.
                - deleteDataConnection is refused while a data set still reads the connection. Deleting a data set removes its imported rows, and the reports and data pipelines that read it lose it.
                """;

            agent.AddTools(
                ListDataConnectionsTool.TheName,
                SaveDataConnectionTool.TheName,
                TestDataConnectionTool.TheName,
                DeleteDataConnectionTool.TheName,
                ListDataConnectionResourcesTool.TheName,
                ListConnectedDataSetsTool.TheName,
                GetConnectedDataSetTool.TheName,
                SaveConnectedDataSetTool.TheName,
                PreviewConnectedDataSetTool.TheName,
                RefreshConnectedDataSetTool.TheName,
                DeleteConnectedDataSetTool.TheName);
        });
    }
}
