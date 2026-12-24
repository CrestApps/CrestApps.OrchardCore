using CrestApps.OrchardCore.Customers.Core;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Customers.Deployments;

/// <summary>
/// Exports every customer's referral code, with the referrals it earned, as a <c>ReferralProfiles</c> recipe step.
/// </summary>
public sealed class ReferralProfilesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ReferralProfilesDeploymentStep>("Commerce");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ReferralProfilesDeploymentStep>("Referral codes");

    /// <inheritdoc/>
    public static string Name => CustomersConstants.Recipes.ReferralProfiles;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
