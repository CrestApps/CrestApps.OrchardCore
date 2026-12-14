using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Agent.DataPipelines;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the data pipeline tools when the Data Pipelines feature is on: they list the step types, create, change,
/// check, preview, publish, run and delete pipelines through the module's own pipeline and run managers, as its designer
/// does. The data sets a pipeline can read are listed by the Report
/// Builder's listReportDataSets and getReportDataSetSchema, which work whether or not Data Pipelines is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelines)]
public sealed class DataPipelinesToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataPipelinesToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DataPipelinesToolsStartup(IStringLocalizer<DataPipelinesToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<QueuedDataPipelineRuns>();

        services.AddCoreAITool<ListDataPipelineStepTypesTool>(ListDataPipelineStepTypesTool.TheName)
            .WithTitle(S["List Data Pipeline Step Types"])
            .WithDescription(S["Lists the step types available on this site by category (source, transform, file, destination) with their input and output ports."])
            .WithCategory(S["Data Pipelines"])
            .Selectable();

        services.AddCoreAITool<ListDataPipelinesTool>(ListDataPipelinesTool.TheName)
            .WithTitle(S["List Data Pipelines"])
            .WithDescription(S["Lists the data pipelines: whether each is enabled and published, and whether it has unpublished changes."])
            .WithCategory(S["Data Pipelines"])
            .Selectable();

        services.AddCoreAITool<GetDataPipelineTool>(GetDataPipelineTool.TheName)
            .WithTitle(S["Get Data Pipeline"])
            .WithDescription(S["Reads a data pipeline's steps, settings and connections with the designer's checks, or one published version. Passwords and keys are never shown."])
            .WithCategory(S["Data Pipelines"])
            .Selectable();

        services.AddCoreAITool<SaveDataPipelineDraftTool>(SaveDataPipelineDraftTool.TheName)
            .WithTitle(S["Save Data Pipeline Draft"])
            .WithDescription(S["Creates a data pipeline or changes an existing one's draft, name, description or whether it may run, and returns the designer's checks."])
            .WithCategory(S["Data Pipelines"])
            .AsWrite()
            .Selectable();

        services.AddCoreAITool<PreviewDataPipelineTool>(PreviewDataPipelineTool.TheName)
            .WithTitle(S["Preview Data Pipeline"])
            .WithDescription(S["Previews a step of a pipeline's draft on a few rows, as the designer's Data tab does. Destinations never run."])
            .WithCategory(S["Data Pipelines"])
            .Selectable();

        services.AddCoreAITool<PublishDataPipelineTool>(PublishDataPipelineTool.TheName)
            .WithTitle(S["Publish Data Pipeline"])
            .WithDescription(S["Publishes a pipeline's draft as a new version. Its runs then read and write data with the publisher's access."])
            .WithCategory(S["Data Pipelines"])
            .AsSecurity()
            .Selectable();

        services.AddCoreAITool<DiscardDataPipelineDraftTool>(DiscardDataPipelineDraftTool.TheName)
            .WithTitle(S["Discard Data Pipeline Draft"])
            .WithDescription(S["Discards a pipeline's unpublished changes."])
            .WithCategory(S["Data Pipelines"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<ListDataPipelineVersionsTool>(ListDataPipelineVersionsTool.TheName)
            .WithTitle(S["List Data Pipeline Versions"])
            .WithDescription(S["Lists a pipeline's published versions and which one runs."])
            .WithCategory(S["Data Pipelines"])
            .Selectable();

        services.AddCoreAITool<RestoreDataPipelineVersionTool>(RestoreDataPipelineVersionTool.TheName)
            .WithTitle(S["Restore Data Pipeline Version"])
            .WithDescription(S["Copies a published version into a pipeline's draft."])
            .WithCategory(S["Data Pipelines"])
            .AsWrite()
            .Selectable();

        services.AddCoreAITool<DeleteDataPipelineTool>(DeleteDataPipelineTool.TheName)
            .WithTitle(S["Delete Data Pipeline"])
            .WithDescription(S["Deletes a pipeline with its versions and run history."])
            .WithCategory(S["Data Pipelines"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<RunDataPipelineTool>(RunDataPipelineTool.TheName)
            .WithTitle(S["Run Data Pipeline"])
            .WithDescription(S["Runs a pipeline's published version now in the background; its destinations deliver what it produces."])
            .WithCategory(S["Data Pipelines"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<ListDataPipelineRunsTool>(ListDataPipelineRunsTool.TheName)
            .WithTitle(S["List Data Pipeline Runs"])
            .WithDescription(S["Lists the recent runs of a pipeline or of every pipeline, with their status."])
            .WithCategory(S["Data Pipelines"])
            .Selectable();

        services.AddCoreAITool<GetDataPipelineRunTool>(GetDataPipelineRunTool.TheName)
            .WithTitle(S["Get Data Pipeline Run"])
            .WithDescription(S["Reads a run: how each step went, what it delivered and its log."])
            .WithCategory(S["Data Pipelines"])
            .Selectable();

        services.AddCoreAITool<CancelDataPipelineRunTool>(CancelDataPipelineRunTool.TheName)
            .WithTitle(S["Cancel Data Pipeline Run"])
            .WithDescription(S["Cancels a queued or running data pipeline run."])
            .WithCategory(S["Data Pipelines"])
            .AsDestructive()
            .Selectable();
    }
}
