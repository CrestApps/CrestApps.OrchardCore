using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Recipes;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Agreements.Deployments;

/// <summary>
/// Exports every agreement type.
/// </summary>
public sealed class AgreementTypesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AgreementTypesDeploymentStep>("Agreements");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AgreementTypesDeploymentStep>("Agreement types");

    /// <inheritdoc/>
    public override string Name => AgreementTypesRecipeStep.RecipeStepName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

internal sealed class AgreementTypesDeploymentSource : CatalogDeploymentSource<AgreementTypesDeploymentStep, AgreementType>
{
    public AgreementTypesDeploymentSource(ICatalogManager<AgreementType> manager)
        : base(AgreementTypesRecipeStep.EntriesName, manager)
    {
    }
}

internal sealed class AgreementTypesDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, AgreementTypesDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<AgreementTypesDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public AgreementTypesDeploymentStepDisplayDriver(IStringLocalizer<AgreementTypesDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(AgreementTypesDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("AgreementTypesDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("AgreementTypesDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(AgreementTypesDeploymentStep step, BuildEditorContext context)
        => View("AgreementTypesDeploymentStep_Fields_Edit", step)
            .Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}

internal sealed class AgreementTypesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(AgreementTypesDeploymentStep);

    protected override string DisplayText => "Agreement Types";

    protected override string Description => "Exports every agreement type.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}