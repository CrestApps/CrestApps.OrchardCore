using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.ResourcePlanning.Recipes;

/// <summary>
/// Creates or updates capacity profiles, matched by <c>ItemId</c>, else by <c>StaffMemberId</c> (a person has one).
/// </summary>
internal sealed class CapacityProfilesRecipeStep : CatalogRecipeStep<CapacityProfile>
{
    public const string EntriesName = "CapacityProfiles";

    private readonly CapacityProfileStore _store;

    public CapacityProfilesRecipeStep(ICatalogManager<CapacityProfile> manager, CapacityProfileStore store)
        : base(ResourcePlanningConstants.RecipeSteps.CapacityProfiles, EntriesName, manager)
    {
        _store = store;
    }

    protected override async ValueTask<CapacityProfile> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } profile)
        {
            return profile;
        }

        return data[nameof(CapacityProfile.StaffMemberId)] is JsonValue value && value.TryGetValue<string>(out var staffMemberId)
            ? await _store.FindByStaffMemberAsync(staffMemberId)
            : null;
    }
}

/// <summary>
/// The schema pieces of the Resource Planning recipe steps.
/// </summary>
internal static class ResourcePlanningRecipeSchemas
{
    public static JsonSchemaBuilder Enum(string description, params string[] values)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Integer).Description(description + " One of " + string.Join(", ", values) + ".");

    public static JsonSchemaBuilder Days(string description)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Array)
            .Items(Enum("A day of the week.", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"))
            .Description(description);

    public static JsonSchemaBuilder Shift()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Days", Days("The days the shift starts on.")),
                ("Start", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The local start, HH:mm:ss.")),
                ("End", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The local end, HH:mm:ss; one not after the start ends the next day.")),
                ("BreakMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("The unpaid break, in minutes.")))
            .Required("Days", "Start", "End")
            .AdditionalProperties(true);
}

/// <summary>
/// The schema of the <c>CapacityProfiles</c> recipe step.
/// </summary>
internal sealed class CapacityProfilesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ResourcePlanningConstants.RecipeSteps.CapacityProfiles;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (CapacityProfilesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The profile id; omit it to match by staff member or create one.")),
                            ("StaffMemberId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The staff member the profile is for.")),
                            ("Source", ResourcePlanningRecipeSchemas.Enum("Where the working time comes from.", "Automatic", "Contract", "ShiftPattern", "WorkforceShifts")),
                            ("MinutesPerDay", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(0).Description("The minutes of each work day of a contract.")),
                            ("WeeklyMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(0).Description("The minutes of a week of a contract, split over the work days.")),
                            ("WorkDays", ResourcePlanningRecipeSchemas.Days("The days of the week a contract works.")),
                            ("Shifts", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(ResourcePlanningRecipeSchemas.Shift()).Description("The shifts of a shift pattern.")),
                            ("HolidayScheduleId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The Business Hours schedule whose closed dates are the person's holidays.")),
                            ("UtilizationTargetPercent", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(0).Maximum(200).Description("The utilization target, in percent.")))
                        .Required("StaffMemberId")
                        .AdditionalProperties(true))
                    .Description("The capacity profiles to create or update by id or staff member.")),
            ],
            [CapacityProfilesRecipeStep.EntriesName]);
}
