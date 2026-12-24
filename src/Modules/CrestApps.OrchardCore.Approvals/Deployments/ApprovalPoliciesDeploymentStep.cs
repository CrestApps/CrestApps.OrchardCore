using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Approvals.Deployments;

/// <summary>
/// Exports the approval policies.
/// </summary>
public sealed class ApprovalPoliciesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ApprovalPoliciesDeploymentStep>("Approvals");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ApprovalPoliciesDeploymentStep>("Approval policies");

    /// <inheritdoc />
    public static string Name => ApprovalsConstants.PoliciesRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
