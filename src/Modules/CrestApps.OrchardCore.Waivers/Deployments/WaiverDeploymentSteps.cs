using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Recipes;
using Json.Schema;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Waivers.Deployments;

/// <summary>
/// Exports every waiver document with its versions.
/// </summary>
public sealed class WaiverDocumentsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<WaiverDocumentsDeploymentStep>("Waivers");
    private static readonly LocalizationSource _title = LocalizationSource.Create<WaiverDocumentsDeploymentStep>("Waiver documents");

    /// <inheritdoc/>
    public override string Name => WaiversConstants.RecipeSteps.Documents;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Exports every waiver signature.
/// </summary>
public sealed class WaiverSignaturesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<WaiverSignaturesDeploymentStep>("Waivers");
    private static readonly LocalizationSource _title = LocalizationSource.Create<WaiverSignaturesDeploymentStep>("Waiver signatures");

    /// <inheritdoc/>
    public override string Name => WaiversConstants.RecipeSteps.Signatures;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every waiver document into a deployment plan's recipe.
/// </summary>
internal sealed class WaiverDocumentsDeploymentSource : CatalogDeploymentSource<WaiverDocumentsDeploymentStep, WaiverDocument>
{
    public WaiverDocumentsDeploymentSource(ICatalogManager<WaiverDocument> manager)
        : base(WaiverDocumentsRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Writes every waiver signature into a deployment plan's recipe.
/// </summary>
internal sealed class WaiverSignaturesDeploymentSource : CatalogDeploymentSource<WaiverSignaturesDeploymentStep, WaiverSignature>
{
    public WaiverSignaturesDeploymentSource(ICatalogManager<WaiverSignature> manager)
        : base(WaiverSignaturesRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Shows the waiver documents step in a deployment plan.
/// </summary>
internal sealed class WaiverDocumentsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, WaiverDocumentsDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<WaiverDocumentsDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public WaiverDocumentsDeploymentStepDisplayDriver(IStringLocalizer<WaiverDocumentsDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(WaiverDocumentsDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("WaiverDocumentsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("WaiverDocumentsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(WaiverDocumentsDeploymentStep step, BuildEditorContext context)
        => View("WaiverDocumentsDeploymentStep_Fields_Edit", step)
            .Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}

/// <summary>
/// Shows the waiver signatures step in a deployment plan.
/// </summary>
internal sealed class WaiverSignaturesDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, WaiverSignaturesDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<WaiverSignaturesDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public WaiverSignaturesDeploymentStepDisplayDriver(IStringLocalizer<WaiverSignaturesDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(WaiverSignaturesDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("WaiverSignaturesDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("WaiverSignaturesDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(WaiverSignaturesDeploymentStep step, BuildEditorContext context)
        => View("WaiverSignaturesDeploymentStep_Fields_Edit", step)
            .Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}

/// <summary>
/// Describes the waiver documents deployment step.
/// </summary>
internal sealed class WaiverDocumentsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(WaiverDocumentsDeploymentStep);

    protected override string DisplayText => "Waiver Documents";

    protected override string Description => "Exports every waiver and consent document with its versions.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

/// <summary>
/// Describes the waiver signatures deployment step.
/// </summary>
internal sealed class WaiverSignaturesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(WaiverSignaturesDeploymentStep);

    protected override string DisplayText => "Waiver Signatures";

    protected override string Description => "Exports every signature of a waiver or consent document.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
