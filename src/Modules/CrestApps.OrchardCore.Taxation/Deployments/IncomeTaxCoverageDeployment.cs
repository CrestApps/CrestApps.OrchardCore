using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Recipes;
using CrestApps.OrchardCore.Taxation.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Deployments;

/// <summary>
/// Exports every tax a site is expected to have rules for.
/// </summary>
public sealed class IncomeTaxCoverageDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<IncomeTaxCoverageDeploymentStep>("Taxation");
    private static readonly LocalizationSource _title = LocalizationSource.Create<IncomeTaxCoverageDeploymentStep>("Expected taxes");

    /// <inheritdoc />
    public static string Name => TaxationConstants.IncomeTaxCoverageRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}

internal sealed class IncomeTaxCoverageDeploymentSource : CatalogDeploymentSource<IncomeTaxCoverageDeploymentStep, IncomeTaxCoverage>
{
    public IncomeTaxCoverageDeploymentSource(IIncomeTaxCoverageManager manager)
        : base(IncomeTaxCoverageRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<IncomeTaxCoverage> Order(IEnumerable<IncomeTaxCoverage> entries)
        => entries.OrderBy(entry => entry.Jurisdiction, StringComparer.Ordinal).ThenBy(entry => entry.TaxCode, StringComparer.Ordinal);
}

internal sealed class IncomeTaxCoverageDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(IncomeTaxCoverageDeploymentStep);

    protected override string DisplayText => "Expected taxes";

    protected override string Description => "Exports every tax a pay run must have a rule for.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
