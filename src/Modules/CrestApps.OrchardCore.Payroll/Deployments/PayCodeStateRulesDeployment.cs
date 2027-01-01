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
/// Exports the pay a state counts differently.
/// </summary>
public sealed class PayCodeStateRulesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<PayCodeStateRulesDeploymentStep>("Payroll");
    private static readonly LocalizationSource _title = LocalizationSource.Create<PayCodeStateRulesDeploymentStep>("State pay rules");

    /// <inheritdoc />
    public static string Name => PayrollConstants.PayCodeStateRulesRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}

internal sealed class PayCodeStateRulesDeploymentSource : CatalogDeploymentSource<PayCodeStateRulesDeploymentStep, PayCodeStateRule>
{
    public PayCodeStateRulesDeploymentSource(IPayCodeStateRuleManager manager)
        : base(PayCodeStateRulesRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<PayCodeStateRule> Order(IEnumerable<PayCodeStateRule> entries)
        => entries.OrderBy(entry => entry.Jurisdiction, StringComparer.Ordinal).ThenBy(entry => entry.Category, StringComparer.Ordinal).ThenBy(entry => entry.FirstDay);
}

internal sealed class PayCodeStateRulesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(PayCodeStateRulesDeploymentStep);

    protected override string DisplayText => "State pay rules";

    protected override string Description => "Exports the pay a state counts differently.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
