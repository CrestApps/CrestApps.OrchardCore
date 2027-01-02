using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Software;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Describes the software license workflow activities to CrestApps Recipes.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class SoftwareWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<SoftwareLicenseCreatedEventSchema>()
            .AddWorkflowActivitySchema<SoftwareLicenseUpdatedEventSchema>()
            .AddWorkflowActivitySchema<SoftwareLicenseDeletedEventSchema>()
            .AddWorkflowActivitySchema<SoftwareLicenseExpiringEventSchema>()
            .AddWorkflowActivitySchema<AssetWarrantyExpiringEventSchema>()
            .AddWorkflowActivitySchema<AssignSoftwareLicenseTaskSchema>();
}
