using CrestApps.OrchardCore.Banking.AchOrigination.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.AchOrigination;

/// <summary>
/// Describes the ACH Origination workflow activities to CrestApps Recipes.
/// </summary>
[Feature(AchOriginationConstants.Features.AchOrigination)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<AchFileTransmittedEventSchema>()
            .AddWorkflowActivitySchema<AchReturnReceivedEventSchema>()
            .AddWorkflowActivitySchema<AchNocReceivedEventSchema>()
            .AddWorkflowActivitySchema<ApplyAchReturnsTaskSchema>();
    }
}
