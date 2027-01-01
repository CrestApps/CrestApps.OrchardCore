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
/// Exports every agency payroll taxes are paid to, with its deposit rules.
/// </summary>
public sealed class TaxAgenciesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<TaxAgenciesDeploymentStep>("Payroll");
    private static readonly LocalizationSource _title = LocalizationSource.Create<TaxAgenciesDeploymentStep>("Tax agencies");

    /// <inheritdoc />
    public static string Name => PayrollConstants.TaxAgenciesRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}

internal sealed class TaxAgenciesDeploymentSource : CatalogDeploymentSource<TaxAgenciesDeploymentStep, TaxAgency>
{
    public TaxAgenciesDeploymentSource(ITaxAgencyManager manager)
        : base(TaxAgenciesRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<TaxAgency> Order(IEnumerable<TaxAgency> entries)
        => entries.OrderBy(entry => entry.Jurisdiction, StringComparer.Ordinal).ThenBy(entry => entry.Group, StringComparer.Ordinal).ThenBy(entry => entry.Code, StringComparer.Ordinal);
}

internal sealed class TaxAgenciesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(TaxAgenciesDeploymentStep);

    protected override string DisplayText => "Tax agencies";

    protected override string Description => "Exports every agency payroll taxes are paid to, with its deposit rules.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
