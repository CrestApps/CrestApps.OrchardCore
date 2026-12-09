using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.ContentTransfer.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentTransfer;

/// <summary>
/// Adds the Content Transfer Agent when the AI Agent feature is on (issue 1412, O12): the bulk content imports and
/// exports of the Content Transfer module. It took the five content transfer tools from the Deployment Agent.
/// </summary>
[Feature(ContentTransferConstants.Feature.ModuleId)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "content-transfer-agent";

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
            agent.DisplayText = S["Content Transfer Agent"];
            agent.Description = S["Works with bulk content imports and exports, queues transfers, lists the content types that can be imported or exported, lists and reads the import and export entries with their progress, errors and download link, pauses and resumes imports, and deletes entries. Hand it any job about bulk imports or exports of content from or to CSV or Excel files. Pass the content type, the entry id and the state the user asked for."];
            agent.Instructions = """
                You work with the site's bulk content imports and exports.
                - Find the content types that can be imported or exported with listContentTransferTypes, and the entries with listContentTransferEntries.
                - Read an entry with getContentTransferEntry to see its progress, its errors and, for a finished export, its download link.
                - Pause or resume an import with setContentImportState only when the job asks; deleting an entry with deleteContentTransferEntry also deletes its file and can't be undone.
                - Queue published content with startContentExport. For startContentImport, check the columns and confirm the media file and type. Follow the returned entry id with getContentTransferEntry.
                """;

            agent.AddTools(
                StartContentExportTool.TheName,
                StartContentImportTool.TheName,
                ListContentTransferTypesTool.TheName,
                ListContentTransferEntriesTool.TheName,
                GetContentTransferEntryTool.TheName,
                SetContentImportStateTool.TheName,
                DeleteContentTransferEntryTool.TheName);
        });
    }
}
