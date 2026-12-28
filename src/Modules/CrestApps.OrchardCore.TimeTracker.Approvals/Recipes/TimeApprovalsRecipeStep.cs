using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Recipes;

/// <summary>
/// Creates or updates time approvals, matched by <c>ItemId</c>, else by person and period, so a period is never
/// approved twice. The entries' own approval state comes with the Time Tracker step.
/// </summary>
internal sealed class TimeApprovalsRecipeStep : CatalogRecipeStep<TimeApproval>
{
    public const string EntriesName = "TimeApprovals";

    private readonly TimeApprovalStore _store;

    public TimeApprovalsRecipeStep(ICatalogManager<TimeApproval> manager, TimeApprovalStore store)
        : base(TimeTrackerConstants.ApprovalsRecipeStepName, EntriesName, manager)
    {
        _store = store;
    }

    protected override async ValueTask<TimeApproval> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } approval)
        {
            return approval;
        }

        return data[nameof(TimeApproval.UserId)] is JsonValue user && user.TryGetValue<string>(out var userId)
            && data[nameof(TimeApproval.PeriodStart)] is JsonValue start && DateOnly.TryParse(start.ToString(), System.Globalization.CultureInfo.InvariantCulture, out var periodStart)
            && data[nameof(TimeApproval.PeriodEnd)] is JsonValue end && DateOnly.TryParse(end.ToString(), System.Globalization.CultureInfo.InvariantCulture, out var periodEnd)
            ? await _store.FindForPeriodAsync(userId, periodStart, periodEnd)
            : null;
    }
}

/// <summary>
/// The schema of the <c>TimeApprovals</c> recipe step.
/// </summary>
internal sealed class TimeApprovalsRecipeStepSchema : RecipeStepSchemaBase
{
    /// <inheritdoc/>
    public override string Name => TimeTrackerConstants.ApprovalsRecipeStepName;

    /// <inheritdoc/>
    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (TimeApprovalsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The time approval id; omit it to match by person and period or create one.")),
                            ("UserId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The person whose time it is, by user id.")),
                            ("UserName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The person's name, for lists.")),
                            ("StaffMemberId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The person's staff record.")),
                            ("PeriodStart", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The first day of the period, in the person's time zone.")),
                            ("PeriodEnd", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The last day of the period.")),
                            ("TimeZoneId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The time zone the days are counted in, such as America/New_York.")),
                            ("PeriodStartUtc", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.DateTime).Description("When the period starts.")),
                            ("PeriodEndUtc", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.DateTime).Description("When the period ends: the start of the day after its last day.")),
                            ("Status", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Open", "Submitted", "Approved", "Rejected", "Posted").Description("Where the approval is.")),
                            ("ApprovalRequestId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The Approvals request of the last submission.")),
                            ("TotalMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The minutes of the period's time when it was last submitted.")),
                            ("BillableMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The minutes of billable-stage time when it was last submitted.")),
                            ("ApprovedThrough", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Approvals or Timesheet.")),
                            ("History", new JsonSchemaBuilder().Type(SchemaValueType.Array | SchemaValueType.Null).Description("What happened to it: Utc, By, Action and Note.")),
                            ("Properties", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("More values of the approval, by name.")))
                        .Required("UserId", "PeriodStart", "PeriodEnd", "PeriodStartUtc", "PeriodEndUtc")
                        .AdditionalProperties(true))
                    .Description("The time approvals to create or update by id, or by person and period.")),
            ],
            [TimeApprovalsRecipeStep.EntriesName]);
}
