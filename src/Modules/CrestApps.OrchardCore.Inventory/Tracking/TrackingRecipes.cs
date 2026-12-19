using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Creates or updates serial numbers and lots, matched by id. Import the stock items first.
/// </summary>
internal sealed class TrackedUnitsRecipeStep : CatalogRecipeStep<TrackedUnit>
{
    /// <summary>
    /// The name of the step's list of records.
    /// </summary>
    public const string EntriesName = "Units";

    public TrackedUnitsRecipeStep(ICatalogManager<TrackedUnit> manager)
        : base(InventoryConstants.TrackedUnitsRecipeStep, EntriesName, manager)
    {
    }
}

/// <summary>
/// The schema of the <c>TrackedUnits</c> recipe step.
/// </summary>
internal sealed class TrackedUnitsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => InventoryConstants.TrackedUnitsRecipeStep;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (TrackedUnitsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The unit's id; omit it to create one.")),
                            ("StockItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The stock item.")),
                            ("Kind", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Serial", "Lot").Description("A serial number or a lot.")),
                            ("Number", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).MaxLength(SerialNumberText.MaxLength).Description("The serial or lot number.")),
                            ("Title", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The stock item's title.")),
                            ("Sku", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The stock item's SKU.")),
                            ("LocationId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The stock location.")),
                            ("Quantity", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Description("Units received: 1 for a serial number.")),
                            ("Issued", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("Units issued.")),
                            ("ExpiresOn", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.Date).Description("The last day a lot may be used.")),
                            ("PurchaseOrderId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The purchase order it was received for.")),
                            ("AssetId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The asset it became.")),
                            ("Note", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("A note.")),
                            ("Issues", new JsonSchemaBuilder().Type(SchemaValueType.Array).Description("Each issue of the units: IssuedFor (Kind:Id), AccountId, Quantity, Utc, ActorName, Reason.")),
                            ("ReceivedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When it was received, in UTC.")))
                        .Required("StockItemId", "Kind", "Number")
                        .AdditionalProperties(true))
                    .Description("The serial numbers and lots to create or update by id.")),
            ],
            [TrackedUnitsRecipeStep.EntriesName]);
}

/// <summary>
/// Writes every serial number and lot into a deployment plan's recipe.
/// </summary>
internal sealed class TrackedUnitsDeploymentSource : CatalogDeploymentSource<TrackedUnitsDeploymentStep, TrackedUnit>
{
    public TrackedUnitsDeploymentSource(ICatalogManager<TrackedUnit> manager)
        : base(TrackedUnitsRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Exports every serial number and lot.
/// </summary>
public sealed class TrackedUnitsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<TrackedUnitsDeploymentStep>("Inventory");
    private static readonly LocalizationSource _title = LocalizationSource.Create<TrackedUnitsDeploymentStep>("Serial numbers and lots");

    /// <inheritdoc/>
    public override string Name => InventoryConstants.TrackedUnitsRecipeStep;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Shows the serial numbers deployment step.
/// </summary>
internal sealed class TrackedUnitsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, TrackedUnitsDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<TrackedUnitsDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public TrackedUnitsDeploymentStepDisplayDriver(IStringLocalizer<TrackedUnitsDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(TrackedUnitsDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("TrackedUnitsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("TrackedUnitsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(TrackedUnitsDeploymentStep step, BuildEditorContext context)
        => View("TrackedUnitsDeploymentStep_Fields_Edit", step).Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}

/// <summary>
/// The schema of the serial numbers deployment step.
/// </summary>
internal sealed class TrackedUnitsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(TrackedUnitsDeploymentStep);

    protected override string DisplayText => "Serial numbers and lots";

    protected override string Description => "Exports every serial number and lot, with where it is, what is left and to whom it was issued.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

/// <summary>
/// The <c>StockHolds</c> step: holds stock for demands, such as purchase requisitions, through the inventory service, so
/// the units held stay in step with the stock items. Each hold asks for the units a demand holds of an item at a
/// location; only what isn't held yet is held, so running the step again holds nothing twice.
/// </summary>
/// <example>
/// <code>
/// { "name": "StockHolds", "Holds": [ { "Demand": "PurchaseRequisition:…", "StockItemId": "…", "LocationId": "default", "Quantity": 2 } ] }
/// </code>
/// </example>
internal sealed class StockHoldsRecipeStep : NamedRecipeStepHandler
{
    private readonly IInventoryService _inventory;

    internal readonly IStringLocalizer S;

    public StockHoldsRecipeStep(IInventoryService inventory, IStringLocalizer<StockHoldsRecipeStep> stringLocalizer)
        : base(InventoryConstants.StockHoldsRecipeStep)
    {
        _inventory = inventory;
        S = stringLocalizer;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        foreach (var token in (context.Step["Holds"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var demandText = Text(token, "Demand");
            var stockItemId = Text(token, "StockItemId");
            var locationId = Text(token, "LocationId") ?? InventoryConstants.DefaultLocationId;
            var quantity = token["Quantity"] is JsonValue value && value.TryGetValue<int>(out var count) ? count : 0;

            if (!RecordRef.TryParse(demandText, out var demand) || string.IsNullOrEmpty(stockItemId) || quantity <= 0)
            {
                context.Errors.Add(S["A stock hold needs a demand (Kind:Id), a stock item and a quantity."]);

                continue;
            }

            var held = (await _inventory.ListForDemandAsync(demand))
                .Where(hold => hold.Status == StockReservationStatus.Held && hold.StockItemId == stockItemId && (hold.LocationId ?? InventoryConstants.DefaultLocationId) == locationId)
                .Sum(hold => hold.Quantity);

            if (held >= quantity)
            {
                continue;
            }

            var result = await _inventory.ReserveForDemandAsync(demand, stockItemId, locationId, quantity - held);

            if (!result.Succeeded)
            {
                context.Errors.Add(S["{0} units of {1} can't be held for {2}: {3}.", quantity - held, stockItemId, demandText, result.Error]);
            }
        }
    }

    private static string Text(JsonObject token, string name)
        => token[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
}

/// <summary>
/// The schema of the <c>StockHolds</c> recipe step.
/// </summary>
internal sealed class StockHoldsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => InventoryConstants.StockHoldsRecipeStep;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                ("Holds", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("Demand", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(3).Description("The demand the units are held for, as Kind:Id, such as PurchaseRequisition:…")),
                            ("StockItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The stock item.")),
                            ("LocationId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The location; the default location when empty.")),
                            ("Quantity", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Description("How many units the demand holds.")))
                        .Required("Demand", "StockItemId", "Quantity")
                        .AdditionalProperties(false))
                    .Description("The units to hold for each demand.")),
            ],
            ["Holds"]);
}

/// <summary>
/// Writes the stock held for demands into a deployment plan's recipe.
/// </summary>
internal sealed class StockHoldsDeploymentSource : DeploymentSourceBase<StockHoldsDeploymentStep>
{
    private const int MaxHolds = 10_000;

    private readonly ISession _session;

    public StockHoldsDeploymentSource(ISession session)
    {
        _session = session;
    }

    protected override async Task ProcessAsync(StockHoldsDeploymentStep step, DeploymentPlanResult result)
    {
        var holds = await _session.Query<StockReservation, StockReservationIndex>(index => index.Demand != null && index.Status == StockReservationStatus.Held, collection: InventoryConstants.CollectionName)
            .OrderBy(index => index.Id)
            .Take(MaxHolds)
            .ListAsync();
        var items = new JsonArray();

        foreach (var group in holds.GroupBy(hold => (hold.Demand, hold.StockItemId, LocationId: hold.LocationId ?? InventoryConstants.DefaultLocationId)))
        {
            items.Add(new JsonObject
            {
                ["Demand"] = group.Key.Demand,
                ["StockItemId"] = group.Key.StockItemId,
                ["LocationId"] = group.Key.LocationId,
                ["Quantity"] = group.Sum(hold => hold.Quantity),
            });
        }

        result.Steps.Add(new JsonObject
        {
            ["name"] = step.Name,
            ["Holds"] = items,
        });
    }
}

/// <summary>
/// Exports the stock held for demands.
/// </summary>
public sealed class StockHoldsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<StockHoldsDeploymentStep>("Inventory");
    private static readonly LocalizationSource _title = LocalizationSource.Create<StockHoldsDeploymentStep>("Stock holds");

    /// <inheritdoc/>
    public override string Name => InventoryConstants.StockHoldsRecipeStep;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Shows the stock holds deployment step.
/// </summary>
internal sealed class StockHoldsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, StockHoldsDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<StockHoldsDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public StockHoldsDeploymentStepDisplayDriver(IStringLocalizer<StockHoldsDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(StockHoldsDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("StockHoldsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("StockHoldsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(StockHoldsDeploymentStep step, BuildEditorContext context)
        => View("StockHoldsDeploymentStep_Fields_Edit", step).Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}

/// <summary>
/// The schema of the stock holds deployment step.
/// </summary>
internal sealed class StockHoldsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(StockHoldsDeploymentStep);

    protected override string DisplayText => "Stock holds";

    protected override string Description => "Exports the stock held for demands, such as purchase requisitions, by demand, item and location.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
