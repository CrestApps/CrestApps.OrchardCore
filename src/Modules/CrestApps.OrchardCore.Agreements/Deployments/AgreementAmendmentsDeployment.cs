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
/// Exports every agreement amendment.
/// </summary>
public sealed class AgreementAmendmentsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AgreementAmendmentsDeploymentStep>("Agreements");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AgreementAmendmentsDeploymentStep>("Agreement amendments");

    /// <inheritdoc/>
    public override string Name => AgreementAmendmentsRecipeStep.RecipeStepName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

internal sealed class AgreementAmendmentsDeploymentSource : CatalogDeploymentSource<AgreementAmendmentsDeploymentStep, AgreementAmendment>
{
    public AgreementAmendmentsDeploymentSource(ICatalogManager<AgreementAmendment> manager)
        : base(AgreementAmendmentsRecipeStep.EntriesName, manager)
    {
    }
}

internal sealed class AgreementAmendmentsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, AgreementAmendmentsDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<AgreementAmendmentsDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public AgreementAmendmentsDeploymentStepDisplayDriver(IStringLocalizer<AgreementAmendmentsDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(AgreementAmendmentsDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("AgreementAmendmentsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("AgreementAmendmentsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(AgreementAmendmentsDeploymentStep step, BuildEditorContext context)
        => View("AgreementAmendmentsDeploymentStep_Fields_Edit", step)
            .Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}

internal sealed class AgreementAmendmentsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(AgreementAmendmentsDeploymentStep);

    protected override string DisplayText => "Agreement Amendments";

    protected override string Description => "Exports every agreement amendment.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}