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
            agent.Description = S["Works with the site's data pipelines: lists them, reads a pipeline's steps, settings and connections with the designer's checks, lists the step types and the settings each takes, creates a pipeline or changes an existing one's draft, previews a step's data, publishes, discards or restores versions, deletes pipelines, runs them, reads and cancels their runs, lists the report data sets a source step can read with their fields, and lists, revokes and deletes the shared links pipelines publish. Hand it any job about data pipelines, their runs or shared links. Pass the pipeline names, the steps the user described and the run or link ids. A run it starts begins only once your reply ends, so it returns the run's link: don't hand it the same run again in this reply to follow it; the user asks how it went in a later message."];
            agent.Instructions = """
                You build and run the site's data pipelines and manage their shared links.
                - Find a pipeline with listDataPipelines and read it with getDataPipeline: its draft (or published definition), with the designer's checks.
                - To design, list the step types with listDataPipelineStepTypes, call it with stepType for each type you use to get its exact settings, and list the data a source can read with listReportDataSets and getReportDataSetSchema. Give every step a StepId, put its settings under Properties keyed by the settings name, and join the ports listDataPipelineStepTypes names.
                - Build in steps: saveDataPipelineDraft creates the pipeline (or changes an existing one's draft) and returns its issues. Fix every error, then preview the last steps with previewDataPipeline and check the rows look right before publishing.
                - publishDataPipeline makes the draft the version that runs. Its runs then read and write data with the signed-in user's access: say so and get a clear yes before publishing. It refuses while there are errors.
                - runDataPipeline runs the published version in the background; its destinations save, upload, send or e-mail files. The run starts only once your reply ends, so it stays Queued until then: don't check or wait for it in the same reply. Give its link and say the user can ask how it went. In a later message, read it with getDataPipelineRun or listDataPipelineRuns, and stop it with cancelDataPipelineRun.
                - Give every link a tool returns as a Markdown link the user can click, such as [Open the run](link) or [Open the designer](link), never as code or plain text.
                - Never ask for or accept passwords, keys or tokens in the chat: the user types them on the pipeline's designer page. A saved step keeps the secrets it already has.
                - discardDataPipelineDraft and deleteDataPipeline can't be undone; restoreDataPipelineVersion copies an older version into the draft.
                - To stop a shared link from working, use revokeSharedLink. deleteSharedLink also deletes what it shared and can't be undone.
                - Times are in the user's time zone. Never claim a change a tool did not make.
                """;

            agent.AddTools(
                ListDataPipelinesTool.TheName,
                GetDataPipelineTool.TheName,
                ListDataPipelineStepTypesTool.TheName,
                SaveDataPipelineDraftTool.TheName,
                PreviewDataPipelineTool.TheName,
                PublishDataPipelineTool.TheName,
                DiscardDataPipelineDraftTool.TheName,
                ListDataPipelineVersionsTool.TheName,
                RestoreDataPipelineVersionTool.TheName,
                DeleteDataPipelineTool.TheName,
                RunDataPipelineTool.TheName,
                ListDataPipelineRunsTool.TheName,
                GetDataPipelineRunTool.TheName,
                CancelDataPipelineRunTool.TheName,
                ListSharedLinksTool.TheName,
                RevokeSharedLinkTool.TheName,
                DeleteSharedLinkTool.TheName);

            agent.AddSupportingTools(
                "listReportDataSets",
                "getReportDataSetSchema");
        });
    }
}
