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
/// Exports every legal holiday that moves a tax deposit.
/// </summary>
public sealed class TaxHolidaysDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<TaxHolidaysDeploymentStep>("Payroll");
    private static readonly LocalizationSource _title = LocalizationSource.Create<TaxHolidaysDeploymentStep>("Tax holidays");

    /// <inheritdoc />
    public static string Name => PayrollConstants.TaxHolidaysRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}

internal sealed class TaxHolidaysDeploymentSource : CatalogDeploymentSource<TaxHolidaysDeploymentStep, TaxHoliday>
{
    public TaxHolidaysDeploymentSource(ITaxHolidayManager manager)
        : base(TaxHolidaysRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<TaxHoliday> Order(IEnumerable<TaxHoliday> entries)
        => entries.OrderBy(entry => entry.Calendar, StringComparer.Ordinal).ThenBy(entry => entry.Month).ThenBy(entry => entry.Day ?? entry.Week * 7);
}

internal sealed class TaxHolidaysDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(TaxHolidaysDeploymentStep);

    protected override string DisplayText => "Tax holidays";

    protected override string Description => "Exports every legal holiday that moves a tax deposit.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
