using CrestApps.OrchardCore.Customers.Core;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Customers.Deployments;

/// <summary>
/// Exports every customer's store credit, with its balance and activity, as a <c>StoreCreditAccounts</c> recipe step.
/// </summary>
public sealed class StoreCreditAccountsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<StoreCreditAccountsDeploymentStep>("Commerce");
    private static readonly LocalizationSource _title = LocalizationSource.Create<StoreCreditAccountsDeploymentStep>("Store credit");

    /// <inheritdoc/>
    public static string Name => CustomersConstants.Recipes.StoreCreditAccounts;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
