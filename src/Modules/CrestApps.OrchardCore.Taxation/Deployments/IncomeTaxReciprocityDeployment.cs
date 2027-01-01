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
/// Exports every agreement between states.
/// </summary>
public sealed class IncomeTaxReciprocityDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<IncomeTaxReciprocityDeploymentStep>("Taxation");
    private static readonly LocalizationSource _title = LocalizationSource.Create<IncomeTaxReciprocityDeploymentStep>("Reciprocity agreements");

    /// <inheritdoc />
    public static string Name => TaxationConstants.IncomeTaxReciprocityRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}

internal sealed class IncomeTaxReciprocityDeploymentSource : CatalogDeploymentSource<IncomeTaxReciprocityDeploymentStep, IncomeTaxReciprocity>
{
    public IncomeTaxReciprocityDeploymentSource(IIncomeTaxReciprocityManager manager)
        : base(IncomeTaxReciprocityRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<IncomeTaxReciprocity> Order(IEnumerable<IncomeTaxReciprocity> entries)
        => entries.OrderBy(entry => entry.Work, StringComparer.Ordinal).ThenBy(entry => entry.Home, StringComparer.Ordinal).ThenBy(entry => entry.EffectiveFrom);
}

internal sealed class IncomeTaxReciprocityDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(IncomeTaxReciprocityDeploymentStep);

    protected override string DisplayText => "Reciprocity agreements";

    protected override string Description => "Exports every agreement between states not to tax each other's residents on wages.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
