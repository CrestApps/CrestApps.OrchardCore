using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Recipes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Deployments;

/// <summary>
/// Exports how each state's local tax codes are found.
/// </summary>
public sealed class LocalTaxCodeRulesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<LocalTaxCodeRulesDeploymentStep>("Payroll");
    private static readonly LocalizationSource _title = LocalizationSource.Create<LocalTaxCodeRulesDeploymentStep>("Local tax codes");

    /// <inheritdoc />
    public static string Name => LocalTaxesConstants.CodeRulesRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}

internal sealed class LocalTaxCodeRulesDeploymentSource : CatalogDeploymentSource<LocalTaxCodeRulesDeploymentStep, LocalTaxCodeRule>
{
    public LocalTaxCodeRulesDeploymentSource(ILocalTaxCodeRuleManager manager)
        : base(LocalTaxCodeRulesRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<LocalTaxCodeRule> Order(IEnumerable<LocalTaxCodeRule> entries)
        => entries.OrderBy(entry => entry.Jurisdiction, StringComparer.Ordinal).ThenBy(entry => entry.FirstDay);
}

internal sealed class LocalTaxCodeRulesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(LocalTaxCodeRulesDeploymentStep);

    protected override string DisplayText => "Local tax codes";

    protected override string Description => "Exports how each state's local tax codes are found.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
