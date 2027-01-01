using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Deployments;

/// <summary>
/// Exports the limits of each kind of garnishment order.
/// </summary>
public sealed class GarnishmentLimitsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<GarnishmentLimitsDeploymentStep>("Payroll");
    private static readonly LocalizationSource _title = LocalizationSource.Create<GarnishmentLimitsDeploymentStep>("Garnishment limits");

    /// <inheritdoc />
    public static string Name => PayrollConstants.GarnishmentLimitsRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}

internal sealed class GarnishmentLimitsDeploymentSource : CatalogDeploymentSource<GarnishmentLimitsDeploymentStep, GarnishmentLimit>
{
    public GarnishmentLimitsDeploymentSource(IGarnishmentLimitManager manager)
        : base(GarnishmentLimitsRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<GarnishmentLimit> Order(IEnumerable<GarnishmentLimit> entries)
        => entries.OrderBy(entry => entry.Priority).ThenBy(entry => entry.FirstDay);
}

internal sealed class GarnishmentLimitsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(GarnishmentLimitsDeploymentStep);

    protected override string DisplayText => "Garnishment limits";

    protected override string Description => "Exports the limits of each kind of garnishment order.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
