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
/// Exports the occupations whose tips qualify.
/// </summary>
public sealed class TippedOccupationsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<TippedOccupationsDeploymentStep>("Payroll");
    private static readonly LocalizationSource _title = LocalizationSource.Create<TippedOccupationsDeploymentStep>("Tipped occupations");

    /// <inheritdoc />
    public static string Name => PayrollConstants.TippedOccupationsRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}

internal sealed class TippedOccupationsDeploymentSource : CatalogDeploymentSource<TippedOccupationsDeploymentStep, TippedOccupation>
{
    public TippedOccupationsDeploymentSource(ITippedOccupationManager manager)
        : base(TippedOccupationsRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<TippedOccupation> Order(IEnumerable<TippedOccupation> entries)
        => entries.OrderBy(entry => entry.Code, StringComparer.Ordinal);
}

internal sealed class TippedOccupationsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(TippedOccupationsDeploymentStep);

    protected override string DisplayText => "Tipped occupations";

    protected override string Description => "Exports the occupations whose tips qualify.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
