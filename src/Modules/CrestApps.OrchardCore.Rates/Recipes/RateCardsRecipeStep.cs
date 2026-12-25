using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.TimeTracker.Services;
using Json.Schema;

namespace CrestApps.OrchardCore.Rates.Recipes;

/// <summary>
/// Creates or updates rate cards, matched by <c>ItemId</c>, else by <c>Name</c>. A line may name its work role by
/// <c>WorkRoleCode</c> and its stage by <c>TimeStageCode</c> (the stage's code or name) instead of their ids, so a
/// recipe written by hand needs no ids; the step turns them into ids before the card is saved and checked.
/// </summary>
internal sealed class RateCardsRecipeStep : CatalogRecipeStep<RateCard>
{
    public const string EntriesName = "RateCards";

    public const string WorkRoleCode = "WorkRoleCode";

    public const string TimeStageCode = "TimeStageCode";

    private readonly IRateCardManager _manager;
    private readonly IWorkRoleManager _workRoles;
    private readonly ITimeStageManager _stages;

    public RateCardsRecipeStep(IRateCardManager manager, IWorkRoleManager workRoles, ITimeStageManager stages)
        : base(RatesConstants.RecipeSteps.RateCards, EntriesName, manager)
    {
        _manager = manager;
        _workRoles = workRoles;
        _stages = stages;
    }

    protected override async ValueTask<RateCard> FindExistingAsync(string id, JsonObject data)
    {
        await ResolveCodesAsync(data);

        if (!string.IsNullOrEmpty(id) && await _manager.FindByIdAsync(id) is { } card)
        {
            return card;
        }

        if (data[nameof(RateCard.Name)] is JsonValue value && value.TryGetValue<string>(out var name) && !string.IsNullOrWhiteSpace(name))
        {
            name = name.Trim();

            return (await _manager.GetAllAsync()).FirstOrDefault(card => string.Equals(card.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }

    protected override async ValueTask<RateCard> NewEntryAsync(JsonObject data)
    {
        await ResolveCodesAsync(data);

        return await base.NewEntryAsync(data);
    }

    // A code that names nothing is kept as the id, so the card's own rule refuses the unknown role or stage by name.
    private async Task ResolveCodesAsync(JsonObject data)
    {
        if (data[nameof(RateCard.Lines)] is not JsonArray lines)
        {
            return;
        }

        List<TimeTracker.Models.TimeStage> stages = null;

        foreach (var line in lines.OfType<JsonObject>())
        {
            if (line[WorkRoleCode] is JsonValue roleValue && roleValue.TryGetValue<string>(out var roleCode) && !string.IsNullOrWhiteSpace(roleCode))
            {
                var role = await _workRoles.FindByCodeAsync(roleCode);

                line[nameof(RateLine.WorkRoleId)] = role?.ItemId ?? roleCode;
                line.Remove(WorkRoleCode);
            }

            if (line[TimeStageCode] is JsonValue stageValue && stageValue.TryGetValue<string>(out var stageCode) && !string.IsNullOrWhiteSpace(stageCode))
            {
                stages ??= (await _stages.GetAllAsync()).ToList();
                var code = stageCode.Trim();
                var stage = stages.FirstOrDefault(stage => string.Equals(stage.Code, code, StringComparison.OrdinalIgnoreCase))
                    ?? stages.FirstOrDefault(stage => string.Equals(stage.Name, code, StringComparison.OrdinalIgnoreCase));

                line[nameof(RateLine.TimeStageId)] = stage?.ItemId ?? code;
                line.Remove(TimeStageCode);
            }
        }
    }
}

/// <summary>
/// The schema of the <c>RateCards</c> recipe step.
/// </summary>
internal sealed class RateCardsRecipeStepSchema : RecipeStepSchemaBase
{
    /// <inheritdoc/>
    public override string Name => RatesConstants.RecipeSteps.RateCards;

    /// <inheritdoc/>
    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (RateCardsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The card id; omit it to match by name or create one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name, such as Standard rates 2027.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Notes about the card.")),
                            ("Currency", new JsonSchemaBuilder().Type(SchemaValueType.String).Pattern("^[A-Za-z]{3}$").Description("The three-letter code of the currency every amount is in.")),
                            ("ScopeKind", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Default, Party, Agreement or Project, or a scope another module adds.")),
                            ("Scope", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The record of the scope as Kind:Id, such as Account:4k...; empty for the default card.")),
                            ("EffectiveFrom", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The first day the card is in force.")),
                            ("EffectiveTo", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The last day, or null while it runs until retired.")),
                            ("DefaultRate", new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null).Minimum(0).Description("The hourly rate of work no line prices.")),
                            ("Status", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Draft", "Active", "Retired").Description("Where the card stands. An active card may not overlap another of its scope and currency.")),
                            ("Lines", new JsonSchemaBuilder()
                                .Type(SchemaValueType.Array)
                                .Items(new JsonSchemaBuilder()
                                    .Type(SchemaValueType.Object)
                                    .Properties(
                                        ("WorkRoleId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The work role id, or null for any role.")),
                                        (RateCardsRecipeStep.WorkRoleCode, new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The work role's code, instead of its id.")),
                                        ("TimeStageId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The Time Tracker stage id, or null for any stage.")),
                                        (RateCardsRecipeStep.TimeStageCode, new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The stage's code or name, instead of its id.")),
                                        ("Kind", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Fixed", "Multiplier").Description("Fixed for an hourly amount, Multiplier for a factor of the role's rate (it needs a stage).")),
                                        ("Value", new JsonSchemaBuilder().Type(SchemaValueType.Number).Minimum(0).Description("The amount or the factor.")))
                                    .Required("Value")
                                    .AdditionalProperties(false))
                                .Description("The rates: at most one per work role and stage.")),
                            ("Properties", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("More values of the card, by name.")))
                        .Required("Name", "Currency")
                        .AdditionalProperties(true))
                    .Description("The rate cards to create or update by id or name.")),
            ],
            [RateCardsRecipeStep.EntriesName]);
}
