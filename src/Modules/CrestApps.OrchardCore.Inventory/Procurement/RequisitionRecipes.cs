using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Creates or updates purchase requisitions, matched by id. Import the stock items they ask for first.
/// </summary>
internal sealed class PurchaseRequisitionsRecipeStep : CatalogRecipeStep<PurchaseRequisition>
{
    /// <summary>
    /// The name of the step's list of records.
    /// </summary>
    public const string EntriesName = "Requisitions";

    public PurchaseRequisitionsRecipeStep(ICatalogManager<PurchaseRequisition> manager)
        : base(InventoryConstants.PurchaseRequisitionsRecipeStep, EntriesName, manager)
    {
    }
}

/// <summary>
/// The schema of the <c>PurchaseRequisitions</c> recipe step.
/// </summary>
internal sealed class PurchaseRequisitionsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => InventoryConstants.PurchaseRequisitionsRecipeStep;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (PurchaseRequisitionsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The requisition id; omit it to create one.")),
                            ("Number", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The requisition number, such as PR-1001; given when empty.")),
                            ("Title", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("What the stock is for.")),
                            ("Demand", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The record the stock is for, as Kind:Id, such as Estimate:4a2f...")),
                            ("AccountId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The content item id of the customer account.")),
                            ("Status", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Draft", "Submitted", "Ordered", "Received", "Delivered", "Canceled").Description("Where it stands.")),
                            ("Currency", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The currency of the estimated unit costs.")),
                            ("LocationId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The stock location the stock is received at.")),
                            ("NeededBy", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.Date).Description("The day the stock is needed by.")),
                            ("Note", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("A note for purchasing.")),
                            ("Lines", new JsonSchemaBuilder()
                                .Type(SchemaValueType.Array)
                                .Items(new JsonSchemaBuilder()
                                    .Type(SchemaValueType.Object)
                                    .Properties(
                                        ("LineId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The line id.")),
                                        ("StockItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The stock item asked for.")),
                                        ("Title", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The item's title.")),
                                        ("Sku", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The item's SKU.")),
                                        ("Quantity", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Description("How many units.")),
                                        ("UnitCost", new JsonSchemaBuilder().Type(SchemaValueType.Number).Minimum(0).Description("The estimated cost of one unit.")),
                                        ("SupplierAccountId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The supplier's account.")),
                                        ("Supplier", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The supplier's name.")),
                                        ("PurchaseOrderId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The purchase order the units are ordered on.")),
                                        ("FromStock", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("Units held from stock.")),
                                        ("Received", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("Units received.")),
                                        ("Delivered", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("Units delivered.")))
                                    .Required("StockItemId", "Quantity")
                                    .AdditionalProperties(true))
                                .Description("What is asked for.")),
                            ("OwnerId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The user who asked for it.")),
                            ("Author", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The name of the user who asked for it.")),
                            ("CreatedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When it was created, in UTC.")))
                        .Required("Title")
                        .AdditionalProperties(true))
                    .Description("The purchase requisitions to create or update by id.")),
            ],
            [PurchaseRequisitionsRecipeStep.EntriesName]);
}

/// <summary>
/// Writes every purchase requisition into a deployment plan's recipe.
/// </summary>
internal sealed class PurchaseRequisitionsDeploymentSource : CatalogDeploymentSource<PurchaseRequisitionsDeploymentStep, PurchaseRequisition>
{
    public PurchaseRequisitionsDeploymentSource(ICatalogManager<PurchaseRequisition> manager)
        : base(PurchaseRequisitionsRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Exports every purchase requisition.
/// </summary>
public sealed class PurchaseRequisitionsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<PurchaseRequisitionsDeploymentStep>("Inventory");
    private static readonly LocalizationSource _title = LocalizationSource.Create<PurchaseRequisitionsDeploymentStep>("Purchase requisitions");

    /// <inheritdoc/>
    public override string Name => InventoryConstants.PurchaseRequisitionsRecipeStep;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Shows the purchase requisitions deployment step.
/// </summary>
internal sealed class PurchaseRequisitionsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, PurchaseRequisitionsDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<PurchaseRequisitionsDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public PurchaseRequisitionsDeploymentStepDisplayDriver(IStringLocalizer<PurchaseRequisitionsDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(PurchaseRequisitionsDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("PurchaseRequisitionsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("PurchaseRequisitionsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(PurchaseRequisitionsDeploymentStep step, BuildEditorContext context)
        => View("PurchaseRequisitionsDeploymentStep_Fields_Edit", step).Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}

/// <summary>
/// The schema of the purchase requisitions deployment step.
/// </summary>
internal sealed class PurchaseRequisitionsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(PurchaseRequisitionsDeploymentStep);

    protected override string DisplayText => "Purchase requisitions";

    protected override string Description => "Exports every purchase requisition, with its lines, suppliers and the purchase orders they are on.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
