using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Recipes;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Approvals.Deployments;

/// <summary>
/// Exports the approval delegations.
/// </summary>
public sealed class ApprovalDelegationsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ApprovalDelegationsDeploymentStep>("Approvals");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ApprovalDelegationsDeploymentStep>("Approval delegations");

    /// <inheritdoc />
    public override string Name => ApprovalsConstants.DelegationsRecipeStepName;

    /// <inheritdoc />
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc />
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

internal sealed class ApprovalDelegationsDeploymentSource : CatalogDeploymentSource<ApprovalDelegationsDeploymentStep, ApprovalDelegation>
{
    public ApprovalDelegationsDeploymentSource(ICatalogManager<ApprovalDelegation> manager)
        : base(ApprovalDelegationsRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<ApprovalDelegation> Order(IEnumerable<ApprovalDelegation> entries)
        => entries.OrderBy(entry => entry.StartsOn).ThenBy(entry => entry.ItemId, StringComparer.Ordinal);
}

internal sealed class ApprovalDelegationsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ApprovalDelegationsDeploymentStep);

    protected override string DisplayText => "Approval delegations";

    protected override string Description => "Exports every approval delegation: whose approvals are handed to whom, and for which days.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
