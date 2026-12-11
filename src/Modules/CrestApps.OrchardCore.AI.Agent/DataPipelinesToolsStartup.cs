using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Agent.DataPipelines;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the tool that lists the data pipeline step types when the Data Pipelines feature is on: it declares the
/// data pipeline permissions and registers the step types. The data sets a pipeline can read are listed by the Report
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
        services.AddCoreAITool<ListDataPipelineStepTypesTool>(ListDataPipelineStepTypesTool.TheName)
            .WithTitle(S["List Data Pipeline Step Types"])
            .WithDescription(S["Lists the step types available on this site by category (source, transform, file, destination) with their input and output ports."])
            .WithCategory(S["Data Pipelines"])
            .Selectable();
    }
}

/// <summary>
/// Registers the tools that list, read and create data pipelines through Orchard Core's DataPipelines deployment and
/// recipe steps, when Data Pipelines and Deployment are on (issue 1412, O13).
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelines, OrchardCoreFeatureIds.Deployment)]
public sealed class DataPipelinesStepRouteToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataPipelinesStepRouteToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DataPipelinesStepRouteToolsStartup(IStringLocalizer<DataPipelinesStepRouteToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListDataPipelinesTool>(ListDataPipelinesTool.TheName)
            .WithTitle(S["List Data Pipelines"])
            .WithDescription(S["Lists the data pipelines with their id, name, description, whether they are enabled and the types of their steps."])
            .WithCategory(S["Data Pipelines"])
            .Selectable();

        services.AddCoreAITool<GetDataPipelineTool>(GetDataPipelineTool.TheName)
            .WithTitle(S["Get Data Pipeline"])
            .WithDescription(S["Reads a data pipeline's steps and settings and the connections between them: its published version, or its draft when it was never published. Passwords are never shown."])
            .WithCategory(S["Data Pipelines"])
            .Selectable();

        services.AddCoreAITool<SaveDataPipelineDraftTool>(SaveDataPipelineDraftTool.TheName)
            .WithTitle(S["Save Data Pipeline Draft"])
            .WithDescription(S["Creates a data pipeline as a draft, with its steps and connections. It is not published: a person reviews and publishes it on its designer page. Existing pipelines are changed on that page."])
            .WithCategory(S["Data Pipelines"])
            .AsWrite()
            .Selectable();
    }
}
