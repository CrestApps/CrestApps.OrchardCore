using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.DataPipelines;
using CrestApps.OrchardCore.AI.Agent.SharedLinks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Data Pipelines Agent with the AI Agent feature (issue 1412, O13): the data pipelines and their step types,
/// the report data sets a source step reads, and the shared links pipelines publish. It took listDataPipelineStepTypes
/// from the Search Agent and the shared-link tools from the Security Agent; each tool joins when its feature is on.
/// </summary>
public sealed class DataPipelinesAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "data-pipelines-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataPipelinesAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DataPipelinesAgentStartup(IStringLocalizer<DataPipelinesAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Data Pipelines Agent"];
            agent.Description = S["Works with the site's data pipelines: lists them, reads a pipeline's steps and connections, lists the step types, creates a new pipeline as a draft for a person to publish, lists the report data sets a source step can read with their fields, and lists, revokes and deletes the shared links pipelines publish. It does not publish, run or change an existing pipeline (a person does that on its designer page). Hand it any job about data pipelines, their steps or shared links. Pass the pipeline names, the steps the user described and the link ids."];
            agent.Instructions = """
                You work with the site's data pipelines and shared links.
                - Find a pipeline with listDataPipelines and read it with getDataPipeline; it shows the published version, or the draft of a pipeline never published.
                - Before you design a pipeline, list the step types with listDataPipelineStepTypes, and the data sets a source can read with listReportDataSets and getReportDataSetSchema. Give every step a StepId and join the ports listDataPipelineStepTypes names.
                - saveDataPipelineDraft only creates a new pipeline as a draft. Tell the user a person reviews and publishes it on its designer page; publishing, runs and changes to existing pipelines happen there.
                - To stop a shared link from working, use revokeSharedLink. deleteSharedLink also deletes what it shared and can't be undone.
                """;

            agent.AddTools(
                ListDataPipelinesTool.TheName,
                GetDataPipelineTool.TheName,
                ListDataPipelineStepTypesTool.TheName,
                SaveDataPipelineDraftTool.TheName,
                ListSharedLinksTool.TheName,
                RevokeSharedLinkTool.TheName,
                DeleteSharedLinkTool.TheName);

            agent.AddSupportingTools(
                "listReportDataSets",
                "getReportDataSetSchema");
        });
    }
}
