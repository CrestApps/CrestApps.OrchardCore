using CrestApps.OrchardCore.Customers.Core;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Customers.Deployments;

/// <summary>
/// Exports every customer's loyalty points, with their activity, as a <c>LoyaltyAccounts</c> recipe step.
/// </summary>
public sealed class LoyaltyAccountsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<LoyaltyAccountsDeploymentStep>("Commerce");
    private static readonly LocalizationSource _title = LocalizationSource.Create<LoyaltyAccountsDeploymentStep>("Loyalty points");

    /// <inheritdoc/>
    public static string Name => CustomersConstants.Recipes.LoyaltyAccounts;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
