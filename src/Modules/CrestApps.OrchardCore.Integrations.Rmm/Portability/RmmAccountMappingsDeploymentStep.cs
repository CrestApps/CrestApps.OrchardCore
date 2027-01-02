using CrestApps.Core.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Portability;

/// <summary>Exports every RMM account mapping.</summary>
public sealed class RmmAccountMappingsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<RmmAccountMappingsDeploymentStep>("Integrations");
    private static readonly LocalizationSource _title = LocalizationSource.Create<RmmAccountMappingsDeploymentStep>("RMM account mappings");

    /// <inheritdoc/>
    public static string Name => RmmConstants.RecipeSteps.AccountMappings;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
