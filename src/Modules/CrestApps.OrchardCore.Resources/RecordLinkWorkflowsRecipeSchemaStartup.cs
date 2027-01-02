using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Resources.Workflows;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Resources;

/// <summary>
/// Describes the record link workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class RecordLinkWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<RecordLinkCreatedEventSchema>()
            .AddWorkflowActivitySchema<RecordLinkRemovedEventSchema>()
            .AddWorkflowActivitySchema<LinkRecordsTaskSchema>()
            .AddWorkflowActivitySchema<UnlinkRecordsTaskSchema>();
    }
}
