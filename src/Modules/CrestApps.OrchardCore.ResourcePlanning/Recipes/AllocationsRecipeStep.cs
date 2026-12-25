using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.ResourcePlanning.Recipes;

/// <summary>
/// Creates or updates allocations, matched by <c>ItemId</c>, else by <c>IdempotencyKey</c>. An imported allocation is
/// written as it is, with its kind and status: the capacity check is the booking command's, and a deployment carries
/// bookings already made.
/// </summary>
internal sealed class AllocationsRecipeStep : CatalogRecipeStep<Allocation>
{
    public const string EntriesName = "Allocations";

    private readonly AllocationStore _store;

    public AllocationsRecipeStep(ICatalogManager<Allocation> manager, AllocationStore store)
        : base(ResourcePlanningConstants.RecipeSteps.Allocations, EntriesName, manager)
    {
        _store = store;
    }

    protected override async ValueTask<Allocation> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } allocation)
        {
            return allocation;
        }

        return data[nameof(Allocation.IdempotencyKey)] is JsonValue value && value.TryGetValue<string>(out var key)
            ? await _store.FindByIdempotencyKeyAsync(key)
            : null;
    }
}

/// <summary>
/// The schema of the <c>Allocations</c> recipe step.
/// </summary>
internal sealed class AllocationsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ResourcePlanningConstants.RecipeSteps.Allocations;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (AllocationsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The allocation id; omit it to match by idempotency key or create one.")),
                            ("WorkItem", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The work, as Kind:Id, such as ProjectTask:4x…; empty holds time without work.")),
                            ("StaffMemberId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The staff member booked; empty books a work role.")),
                            ("WorkRoleId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The work role the hours need.")),
                            ("StartDate", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The first date, yyyy-MM-dd.")),
                            ("EndDate", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The last date, yyyy-MM-dd.")),
                            ("MinutesPerDay", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(1).Description("The minutes of each working day; give this or TotalMinutes.")),
                            ("TotalMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(1).Description("The minutes spread over the working days of the range.")),
                            ("Kind", ResourcePlanningRecipeSchemas.Enum("How firmly the hours are booked.", "Soft", "Hard")),
                            ("Status", ResourcePlanningRecipeSchemas.Enum("Whether the allocation still books time.", "Active", "Released")),
                            ("Notes", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("A note.")),
                            ("OverrideReason", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Why confirmed hours were allowed over capacity.")),
                            ("IdempotencyKey", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("A key that identifies the booking across sites.")))
                        .Required("StartDate", "EndDate")
                        .AdditionalProperties(true))
                    .Description("The allocations to create or update by id or idempotency key.")),
            ],
            [AllocationsRecipeStep.EntriesName]);
}
