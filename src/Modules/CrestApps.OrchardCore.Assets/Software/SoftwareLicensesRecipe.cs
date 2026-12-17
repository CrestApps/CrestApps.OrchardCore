using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Creates or updates software licenses, matched by id. Import the assets they are installed on first.
/// </summary>
internal sealed class SoftwareLicensesRecipeStep : CatalogRecipeStep<SoftwareLicense>
{
    /// <summary>
    /// The name of the step's list of records.
    /// </summary>
    public const string EntriesName = "Licenses";

    public SoftwareLicensesRecipeStep(ICatalogManager<SoftwareLicense> manager)
        : base(AssetsConstants.SoftwareLicensesRecipeStep, EntriesName, manager)
    {
    }
}

/// <summary>
/// The schema of the <c>SoftwareLicenses</c> recipe step.
/// </summary>
internal sealed class SoftwareLicensesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => AssetsConstants.SoftwareLicensesRecipeStep;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (SoftwareLicensesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The license id; omit it to create one.")),
                            ("Number", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The license number, such as SL-00042; given when empty.")),
                            ("Product", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The product.")),
                            ("Version", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The version or edition.")),
                            ("Publisher", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Who publishes the product.")),
                            ("Reference", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The order or contract it was bought under; never the license key.")),
                            ("Seats", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("How many installations it allows; 0 for no limit.")),
                            ("ExpiresOn", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.Date).Description("The last day it is valid; empty when it doesn't expire.")),
                            ("AccountId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The content item id of the account it belongs to.")),
                            ("AssetIds", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The ItemIds of the assets it is installed on.")),
                            ("Notes", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Notes about it.")),
                            ("ExpiryNoticeSentFor", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.Date).Description("The expiry date a notice was sent for.")),
                            ("CreatedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When it was created, in UTC.")),
                            ("ModifiedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When it last changed, in UTC.")),
                            ("Properties", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("More values of the license, by name.")))
                        .Required("Product")
                        .AdditionalProperties(true))
                    .Description("The software licenses to create or update by id.")),
            ],
            [SoftwareLicensesRecipeStep.EntriesName]);
}

/// <summary>
/// Writes every software license into a deployment plan's recipe.
/// </summary>
internal sealed class SoftwareLicensesDeploymentSource : CatalogDeploymentSource<SoftwareLicensesDeploymentStep, SoftwareLicense>
{
    public SoftwareLicensesDeploymentSource(ICatalogManager<SoftwareLicense> manager)
        : base(SoftwareLicensesRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Exports every software license.
/// </summary>
public sealed class SoftwareLicensesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<SoftwareLicensesDeploymentStep>("Asset");
    private static readonly LocalizationSource _title = LocalizationSource.Create<SoftwareLicensesDeploymentStep>("Software licenses");

    /// <inheritdoc/>
    public override string Name => AssetsConstants.SoftwareLicensesRecipeStep;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Shows the software licenses deployment step.
/// </summary>
internal sealed class SoftwareLicensesDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, SoftwareLicensesDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<SoftwareLicensesDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public SoftwareLicensesDeploymentStepDisplayDriver(IStringLocalizer<SoftwareLicensesDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(SoftwareLicensesDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("SoftwareLicensesDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("SoftwareLicensesDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(SoftwareLicensesDeploymentStep step, BuildEditorContext context)
        => View("SoftwareLicensesDeploymentStep_Fields_Edit", step).Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}

/// <summary>
/// The schema of the software licenses deployment step.
/// </summary>
internal sealed class SoftwareLicensesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(SoftwareLicensesDeploymentStep);

    protected override string DisplayText => "Software licenses";

    protected override string Description => "Exports every software license, with its seats, expiry, account and the assets it is installed on.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
