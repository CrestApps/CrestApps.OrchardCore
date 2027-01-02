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
/// Exports the layouts of the agencies' files.
/// </summary>
public sealed class PayrollFileLayoutsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<PayrollFileLayoutsDeploymentStep>("Payroll");
    private static readonly LocalizationSource _title = LocalizationSource.Create<PayrollFileLayoutsDeploymentStep>("File layouts");

    /// <inheritdoc />
    public static string Name => PayrollConstants.PayrollFileLayoutsRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}

internal sealed class PayrollFileLayoutsDeploymentSource : CatalogDeploymentSource<PayrollFileLayoutsDeploymentStep, PayrollFileLayout>
{
    public PayrollFileLayoutsDeploymentSource(IPayrollFileLayoutManager manager)
        : base(PayrollFileLayoutsRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<PayrollFileLayout> Order(IEnumerable<PayrollFileLayout> entries)
        => entries.OrderBy(entry => entry.Format).ThenBy(entry => entry.File, StringComparer.Ordinal).ThenBy(entry => entry.FirstYear);
}

internal sealed class PayrollFileLayoutsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(PayrollFileLayoutsDeploymentStep);

    protected override string DisplayText => "File layouts";

    protected override string Description => "Exports the layouts of the agencies' files.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
