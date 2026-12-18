using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Inventory.Suppliers;

/// <summary>
/// Creates or replaces supplier price lists, matched by id, else by the supplier's account: a list imported for a
/// supplier that has one replaces its prices. The lists are checked by the same rules as the supplier's editor. Import
/// the supplier accounts and the stock items first.
/// </summary>
internal sealed class SupplierPricesRecipeStep : CatalogRecipeStep<SupplierPriceList>
{
    /// <summary>
    /// The name of the step's list of records.
    /// </summary>
    public const string EntriesName = "PriceLists";

    private readonly SupplierPriceListStore _store;

    public SupplierPricesRecipeStep(ICatalogManager<SupplierPriceList> manager, SupplierPriceListStore store)
        : base(InventoryConstants.SupplierPricesRecipeStep, EntriesName, manager)
    {
        _store = store;
    }

    protected override async ValueTask<SupplierPriceList> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } byId)
        {
            return byId;
        }

        var supplier = data?[nameof(SupplierPriceList.SupplierAccountId)] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

        return await _store.FindBySupplierAsync(supplier);
    }
}

/// <summary>
/// The schema of the <c>SupplierPrices</c> recipe step.
/// </summary>
internal sealed class SupplierPricesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => InventoryConstants.SupplierPricesRecipeStep;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (SupplierPricesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The price list id; omit it to match the supplier's list.")),
                            ("SupplierAccountId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The content item id of the supplier's account.")),
                            ("Currency", new JsonSchemaBuilder().Type(SchemaValueType.String).Pattern("^[A-Za-z]{3}$").Description("The ISO-4217 currency of the prices: the supplier's.")),
                            ("Prices", new JsonSchemaBuilder()
                                .Type(SchemaValueType.Array)
                                .Items(new JsonSchemaBuilder()
                                    .Type(SchemaValueType.Object)
                                    .Properties(
                                        ("ProductId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The product's content item id; or give the Sku.")),
                                        ("VariantId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The variant, or none for every variant of the product.")),
                                        ("Sku", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The SKU of the product or variant counted in stock, used when ProductId is left out.")),
                                        ("Title", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The item's title, filled from the stock item when left out.")),
                                        ("MinQuantity", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Description("The quantity the price starts at (a quantity break); 1 when left out.")),
                                        ("UnitCost", new JsonSchemaBuilder().Type(SchemaValueType.Number).Minimum(0).Description("The cost of one unit, in the list's currency.")),
                                        ("ValidFrom", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.Date).Description("The first day the price is valid.")),
                                        ("ValidTo", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.Date).Description("The last day the price is valid.")),
                                        ("LeadTimeDays", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(0).Maximum(365).Description("Days to deliver at this price; the supplier's usual lead time when left out.")))
                                    .Required("UnitCost")
                                    .AdditionalProperties(true))
                                .Description("The prices.")))
                        .Required("SupplierAccountId", "Currency")
                        .AdditionalProperties(true))
                    .Description("The supplier price lists to create or replace, by id or supplier.")),
            ],
            [SupplierPricesRecipeStep.EntriesName]);
}

/// <summary>
/// Writes every supplier price list into a deployment plan's recipe.
/// </summary>
internal sealed class SupplierPricesDeploymentSource : CatalogDeploymentSource<SupplierPricesDeploymentStep, SupplierPriceList>
{
    public SupplierPricesDeploymentSource(ICatalogManager<SupplierPriceList> manager)
        : base(SupplierPricesRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Exports every supplier price list.
/// </summary>
public sealed class SupplierPricesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<SupplierPricesDeploymentStep>("Inventory");
    private static readonly LocalizationSource _title = LocalizationSource.Create<SupplierPricesDeploymentStep>("Supplier price lists");

    /// <inheritdoc/>
    public override string Name => InventoryConstants.SupplierPricesRecipeStep;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Shows the supplier price lists deployment step.
/// </summary>
internal sealed class SupplierPricesDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, SupplierPricesDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<SupplierPricesDeploymentStepDisplayDriver>("Export");

    public override IDisplayResult Display(SupplierPricesDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("SupplierPricesDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("SupplierPricesDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(SupplierPricesDeploymentStep step, BuildEditorContext context)
        => View("SupplierPricesDeploymentStep_Fields_Edit", step).Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}

/// <summary>
/// The schema of the supplier price lists deployment step.
/// </summary>
internal sealed class SupplierPricesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(SupplierPricesDeploymentStep);

    protected override string DisplayText => "Supplier price lists";

    protected override string Description => "Exports every supplier price list, with its prices, quantity breaks, valid days and lead times.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
