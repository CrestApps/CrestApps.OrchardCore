using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.TimeTracker.Approvals.Recipes;
using CrestApps.OrchardCore.TimeTracker.Models;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Deployments;

/// <summary>
/// Exports every time approval.
/// </summary>
public sealed class TimeApprovalsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<TimeApprovalsDeploymentStep>("Time Tracker");
    private static readonly LocalizationSource _title = LocalizationSource.Create<TimeApprovalsDeploymentStep>("Time approvals");

    /// <inheritdoc/>
    public override string Name => TimeTrackerConstants.ApprovalsRecipeStepName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every time approval into a deployment plan's recipe, earliest period first.
/// </summary>
internal sealed class TimeApprovalsDeploymentSource : CatalogDeploymentSource<TimeApprovalsDeploymentStep, TimeApproval>
{
    public TimeApprovalsDeploymentSource(ICatalogManager<TimeApproval> manager)
        : base(TimeApprovalsRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<TimeApproval> Order(IEnumerable<TimeApproval> entries)
        => entries.OrderBy(approval => approval.PeriodStart).ThenBy(approval => approval.UserId, StringComparer.Ordinal);
}

/// <summary>
/// Describes the time approvals deployment step.
/// </summary>
internal sealed class TimeApprovalsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(TimeApprovalsDeploymentStep);

    protected override string DisplayText => "Time approvals";

    protected override string Description => "Exports every time approval: whose period, its status and its history.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
