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
/// Exports the days to report a new hire.
/// </summary>
public sealed class NewHireReportingRulesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<NewHireReportingRulesDeploymentStep>("Payroll");
    private static readonly LocalizationSource _title = LocalizationSource.Create<NewHireReportingRulesDeploymentStep>("New hire rules");

    /// <inheritdoc />
    public static string Name => PayrollConstants.NewHireReportingRulesRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}

internal sealed class NewHireReportingRulesDeploymentSource : CatalogDeploymentSource<NewHireReportingRulesDeploymentStep, NewHireReportingRule>
{
    public NewHireReportingRulesDeploymentSource(INewHireReportingRuleManager manager)
        : base(NewHireReportingRulesRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<NewHireReportingRule> Order(IEnumerable<NewHireReportingRule> entries)
        => entries.OrderBy(entry => entry.Jurisdiction, StringComparer.Ordinal).ThenBy(entry => entry.FirstDay);
}

internal sealed class NewHireReportingRulesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(NewHireReportingRulesDeploymentStep);

    protected override string DisplayText => "New hire rules";

    protected override string Description => "Exports the days to report a new hire.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
