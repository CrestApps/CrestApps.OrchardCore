using CrestApps.Core.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Portability;

/// <summary>Exports every RMM connection.</summary>
public sealed class RmmConnectionsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<RmmConnectionsDeploymentStep>("Integrations");
    private static readonly LocalizationSource _title = LocalizationSource.Create<RmmConnectionsDeploymentStep>("RMM connections");

    /// <inheritdoc/>
    public static string Name => RmmConstants.RecipeSteps.Connections;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
