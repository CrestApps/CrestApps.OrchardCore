using System.Globalization;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using Json.Schema;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>Starts when hours are booked. Input: AllocationId, StaffMemberId, WorkRoleId, WorkItem, Kind, StartDate, EndDate.</summary>
public sealed class AllocationBookedEvent(IStringLocalizer<AllocationBookedEvent> stringLocalizer) : ResourcePlanningEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AllocationBookedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Allocation Booked"];
}

/// <summary>Starts when an allocation is moved, resized, reassigned or confirmed. Input: the allocation's fields and PreviousKind, PreviousStaffMemberId.</summary>
public sealed class AllocationChangedEvent(IStringLocalizer<AllocationChangedEvent> stringLocalizer) : ResourcePlanningEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AllocationChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Allocation Changed"];
}

/// <summary>Starts when an allocation is released. Input: the allocation's fields and ReleaseReason.</summary>
public sealed class AllocationReleasedEvent(IStringLocalizer<AllocationReleasedEvent> stringLocalizer) : ResourcePlanningEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AllocationReleasedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Allocation Released"];
}

/// <summary>Starts when an allocation is deleted. Input: the allocation's fields.</summary>
public sealed class AllocationDeletedEvent(IStringLocalizer<AllocationDeletedEvent> stringLocalizer) : ResourcePlanningEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AllocationDeletedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Allocation Deleted"];
}

/// <summary>Starts when a person's confirmed hours go over their capacity. Input: StaffMemberId, Dates, AllocationIds.</summary>
public sealed class OverallocationDetectedEvent(IStringLocalizer<OverallocationDetectedEvent> stringLocalizer) : ResourcePlanningEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(OverallocationDetectedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Overallocation Detected"];
}

/// <summary>
/// Books hours of a person or a work role for a piece of work, as the site: confirmed hours over capacity need a reason.
/// </summary>
public sealed class BookAllocationTask : ResourcePlanningTaskActivity<BookAllocationTask>
{
    private readonly IAllocationService _allocations;

    /// <summary>
    /// Initializes a new instance of the <see cref="BookAllocationTask"/> class.
    /// </summary>
    public BookAllocationTask(IAllocationService allocations, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<BookAllocationTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _allocations = allocations;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Book Allocation"];

    /// <summary>Gets or sets the staff member, by id (Liquid).</summary>
    public string StaffMember { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the work role, by id (Liquid).</summary>
    public string WorkRole { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the work, as Kind:Id (Liquid).</summary>
    public string WorkItem { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the first day, yyyy-MM-dd (Liquid).</summary>
    public string StartDate { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the last day, yyyy-MM-dd (Liquid).</summary>
    public string EndDate { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the hours (Liquid).</summary>
    public string Hours { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets whether the hours are each day's or the total's: Day or Total (Liquid).</summary>
    public string Per { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the kind: Soft or Hard (Liquid).</summary>
    public string Kind { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets why confirmed hours may go over capacity (Liquid).</summary>
    public string Reason { get => GetProperty<string>(); set => SetProperty(value); }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var start = AllocationTaskValues.Date(await EvaluateAsync(StartDate, workflowContext));
        var end = AllocationTaskValues.Date(await EvaluateAsync(EndDate, workflowContext)) ?? start;
        var hours = AllocationTaskValues.Minutes(await EvaluateAsync(Hours, workflowContext));

        if (start is null || hours is null)
        {
            return Outcome("NotFound");
        }

        var total = string.Equals(await EvaluateAsync(Per, workflowContext), "Total", StringComparison.OrdinalIgnoreCase);
        var result = await _allocations.BookAsync(new AllocationRequest
        {
            StaffMemberId = await EvaluateAsync(StaffMember, workflowContext),
            WorkRoleId = await EvaluateAsync(WorkRole, workflowContext),
            WorkItem = RecordRef.TryParse(await EvaluateAsync(WorkItem, workflowContext), out var item) ? item : default,
            StartDate = start.Value,
            EndDate = end.Value,
            MinutesPerDay = total ? null : hours,
            TotalMinutes = total ? hours : null,
            Kind = Enum.TryParse<AllocationKind>(await EvaluateAsync(Kind, workflowContext), ignoreCase: true, out var kind) ? kind : AllocationKind.Soft,
            OverrideReason = await EvaluateAsync(Reason, workflowContext),
        }, actor: null);

        workflowContext.LastResult = result.Allocation?.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}

/// <summary>
/// Moves an allocation to other dates, keeping its hours and kind.
/// </summary>
public sealed class MoveAllocationTask : ResourcePlanningTaskActivity<MoveAllocationTask>
{
    private readonly IAllocationService _allocations;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoveAllocationTask"/> class.
    /// </summary>
    public MoveAllocationTask(IAllocationService allocations, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<MoveAllocationTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _allocations = allocations;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Move Allocation"];

    /// <summary>Gets or sets the allocation, by id (Liquid).</summary>
    public string Allocation { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the new first day, yyyy-MM-dd (Liquid).</summary>
    public string StartDate { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the new last day, yyyy-MM-dd (Liquid).</summary>
    public string EndDate { get => GetProperty<string>(); set => SetProperty(value); }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var start = AllocationTaskValues.Date(await EvaluateAsync(StartDate, workflowContext));

        if (await _allocations.FindAsync(await EvaluateAsync(Allocation, workflowContext)) is not { } allocation || start is null)
        {
            return Outcome("NotFound");
        }

        var end = AllocationTaskValues.Date(await EvaluateAsync(EndDate, workflowContext)) ?? start.Value.AddDays(allocation.EndDate.DayNumber - allocation.StartDate.DayNumber);
        var request = AllocationTaskValues.RequestOf(allocation);

        request.StartDate = start.Value;
        request.EndDate = end;

        var result = await _allocations.ChangeAsync(allocation.ItemId, request, actor: null);

        workflowContext.LastResult = allocation.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}

/// <summary>
/// Confirms a tentative allocation: its hours become hard, with the over-capacity rule.
/// </summary>
public sealed class ConfirmAllocationTask : ResourcePlanningTaskActivity<ConfirmAllocationTask>
{
    private readonly IAllocationService _allocations;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConfirmAllocationTask"/> class.
    /// </summary>
    public ConfirmAllocationTask(IAllocationService allocations, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ConfirmAllocationTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _allocations = allocations;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Confirm Allocation"];

    /// <summary>Gets or sets the allocation, by id (Liquid).</summary>
    public string Allocation { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets why the hours may go over capacity (Liquid).</summary>
    public string Reason { get => GetProperty<string>(); set => SetProperty(value); }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        if (await _allocations.FindAsync(await EvaluateAsync(Allocation, workflowContext)) is not { } allocation)
        {
            return Outcome("NotFound");
        }

        var request = AllocationTaskValues.RequestOf(allocation);

        request.Kind = AllocationKind.Hard;
        request.OverrideReason = await EvaluateAsync(Reason, workflowContext) ?? allocation.OverrideReason;

        var result = await _allocations.ChangeAsync(allocation.ItemId, request, actor: null);

        workflowContext.LastResult = allocation.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}

/// <summary>
/// Releases an allocation: its hours no longer count as booked.
/// </summary>
public sealed class ReleaseAllocationTask : ResourcePlanningTaskActivity<ReleaseAllocationTask>
{
    private readonly IAllocationService _allocations;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReleaseAllocationTask"/> class.
    /// </summary>
    public ReleaseAllocationTask(IAllocationService allocations, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ReleaseAllocationTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _allocations = allocations;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Release Allocation"];

    /// <summary>Gets or sets the allocation, by id (Liquid).</summary>
    public string Allocation { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets why (Liquid).</summary>
    public string Reason { get => GetProperty<string>(); set => SetProperty(value); }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var id = await EvaluateAsync(Allocation, workflowContext);

        if (await _allocations.FindAsync(id) is null)
        {
            return Outcome("NotFound");
        }

        var result = await _allocations.ReleaseAsync(id, await EvaluateAsync(Reason, workflowContext), actor: null);

        workflowContext.LastResult = id;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}

/// <summary>
/// Reads the values of the allocation tasks.
/// </summary>
internal static class AllocationTaskValues
{
    public static DateOnly? Date(string value)
        => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    public static int? Minutes(string hours)
        => decimal.TryParse(hours, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && value > 0
            ? (int)Math.Round(value * 60, MidpointRounding.AwayFromZero)
            : null;

    public static AllocationRequest RequestOf(Allocation allocation)
        => new()
        {
            WorkItem = allocation.WorkItem,
            StaffMemberId = allocation.StaffMemberId,
            WorkRoleId = allocation.WorkRoleId,
            StartDate = allocation.StartDate,
            EndDate = allocation.EndDate,
            MinutesPerDay = allocation.MinutesPerDay,
            TotalMinutes = allocation.TotalMinutes,
            Kind = allocation.Kind,
            OverrideReason = allocation.OverrideReason,
            Notes = allocation.Notes,
        };
}

/// <summary>
/// Starts the allocation events once each change is saved.
/// </summary>
internal sealed class AllocationWorkflowObserver : IResourcePlanningObserver
{
    public Task AllocationBookedAsync(Allocation allocation, CancellationToken cancellationToken = default)
        => Trigger(nameof(AllocationBookedEvent), AllocationWorkflowInput.Of(allocation), allocation.ItemId);

    public Task AllocationChangedAsync(Allocation allocation, Allocation previous, CancellationToken cancellationToken = default)
    {
        var input = AllocationWorkflowInput.Of(allocation);

        input["PreviousKind"] = previous?.Kind.ToString();
        input["PreviousStaffMemberId"] = previous?.StaffMemberId;
        input["PreviousStartDate"] = previous?.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        return Trigger(nameof(AllocationChangedEvent), input, allocation.ItemId);
    }

    public Task AllocationReleasedAsync(Allocation allocation, CancellationToken cancellationToken = default)
    {
        var input = AllocationWorkflowInput.Of(allocation);

        input["ReleaseReason"] = allocation.ReleaseReason;

        return Trigger(nameof(AllocationReleasedEvent), input, allocation.ItemId);
    }

    public Task OverallocationDetectedAsync(string staffMemberId, IReadOnlyList<DateOnly> dates, IReadOnlyList<Allocation> allocations, CancellationToken cancellationToken = default)
        => Trigger(nameof(OverallocationDetectedEvent), new Dictionary<string, object>
        {
            ["StaffMemberId"] = staffMemberId,
            ["Dates"] = dates.Select(date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray(),
            ["AllocationIds"] = allocations.Select(allocation => allocation.ItemId).ToArray(),
        }, staffMemberId);

    private static Task Trigger(string eventName, Dictionary<string, object> input, string correlationId)
    {
        ResourcePlanningWorkflowTrigger.Trigger(eventName, input, correlationId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Starts <see cref="AllocationDeletedEvent"/> after an allocation is deleted, whoever deleted it.
/// </summary>
internal sealed class AllocationWorkflowHandler : CatalogEntryHandlerBase<Allocation>
{
    public override Task DeletedAsync(DeletedContext<Allocation> context, CancellationToken cancellationToken = default)
    {
        ResourcePlanningWorkflowTrigger.Trigger(nameof(AllocationDeletedEvent), AllocationWorkflowInput.Of(context.Model), context.Model.ItemId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// The input the allocation events start workflows with: ids and the fields that describe the booking.
/// </summary>
internal static class AllocationWorkflowInput
{
    public static Dictionary<string, object> Of(Allocation allocation)
        => new()
        {
            ["AllocationId"] = allocation.ItemId,
            ["StaffMemberId"] = allocation.StaffMemberId,
            ["WorkRoleId"] = allocation.WorkRoleId,
            ["WorkItem"] = allocation.WorkItem.IsEmpty ? null : allocation.WorkItem.ToString(),
            ["Kind"] = allocation.Kind.ToString(),
            ["Status"] = allocation.Status.ToString(),
            ["StartDate"] = allocation.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["EndDate"] = allocation.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["MinutesPerDay"] = allocation.MinutesPerDay,
            ["TotalMinutes"] = allocation.TotalMinutes,
        };
}

internal sealed class AllocationBookedEventSchema : ResourcePlanningEventSchema
{
    public override string Name => nameof(AllocationBookedEvent);

    protected override string DisplayText => "Allocation Booked";

    protected override string Description => "Starts when hours are booked. Input: AllocationId, StaffMemberId, WorkRoleId, WorkItem, Kind, Status, StartDate, EndDate, MinutesPerDay and TotalMinutes.";
}

internal sealed class AllocationChangedEventSchema : ResourcePlanningEventSchema
{
    public override string Name => nameof(AllocationChangedEvent);

    protected override string DisplayText => "Allocation Changed";

    protected override string Description => "Starts when an allocation is moved, resized, reassigned or confirmed. Input: the allocation's fields and PreviousKind, PreviousStaffMemberId and PreviousStartDate.";
}

internal sealed class AllocationReleasedEventSchema : ResourcePlanningEventSchema
{
    public override string Name => nameof(AllocationReleasedEvent);

    protected override string DisplayText => "Allocation Released";

    protected override string Description => "Starts when an allocation is released, by a person or because its work was cancelled or done. Input: the allocation's fields and ReleaseReason.";
}

internal sealed class AllocationDeletedEventSchema : ResourcePlanningEventSchema
{
    public override string Name => nameof(AllocationDeletedEvent);

    protected override string DisplayText => "Allocation Deleted";

    protected override string Description => "Starts when an allocation is deleted. Input: the allocation's fields.";
}

internal sealed class OverallocationDetectedEventSchema : ResourcePlanningEventSchema
{
    public override string Name => nameof(OverallocationDetectedEvent);

    protected override string DisplayText => "Overallocation Detected";

    protected override string Description => "Starts when a person's confirmed hours go over their capacity: a booking with an override, or approved time off. Input: StaffMemberId, Dates and AllocationIds.";
}

internal sealed class BookAllocationTaskSchema : ResourcePlanningTaskSchema
{
    public override string Name => nameof(BookAllocationTask);

    protected override string DisplayText => "Book Allocation";

    protected override string Description => "Books hours of a person or a work role for a piece of work; confirmed hours over capacity need a reason.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("StaffMember", Text("The staff member, by id; empty books a work role."));
        yield return ("WorkRole", Text("The work role, by id."));
        yield return ("WorkItem", Text("The work, as Kind:Id."));
        yield return ("StartDate", Text("The first day, yyyy-MM-dd."));
        yield return ("EndDate", Text("The last day, yyyy-MM-dd."));
        yield return ("Hours", Text("The hours, such as 4 or 7.5."));
        yield return ("Per", Text("Day for each working day, or Total for all of them."));
        yield return ("Kind", Text("Soft or Hard."));
        yield return ("Reason", Text("Why confirmed hours may go over capacity."));
    }
}

internal sealed class MoveAllocationTaskSchema : ResourcePlanningTaskSchema
{
    public override string Name => nameof(MoveAllocationTask);

    protected override string DisplayText => "Move Allocation";

    protected override string Description => "Moves an allocation to other dates, keeping its hours and kind.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Allocation", Text("The allocation, by id."));
        yield return ("StartDate", Text("The new first day, yyyy-MM-dd."));
        yield return ("EndDate", Text("The new last day, yyyy-MM-dd; empty keeps the length."));
    }
}

internal sealed class ConfirmAllocationTaskSchema : ResourcePlanningTaskSchema
{
    public override string Name => nameof(ConfirmAllocationTask);

    protected override string DisplayText => "Confirm Allocation";

    protected override string Description => "Confirms a tentative allocation; confirmed hours over capacity need a reason.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Allocation", Text("The allocation, by id."));
        yield return ("Reason", Text("Why the hours may go over capacity."));
    }
}

internal sealed class ReleaseAllocationTaskSchema : ResourcePlanningTaskSchema
{
    public override string Name => nameof(ReleaseAllocationTask);

    protected override string DisplayText => "Release Allocation";

    protected override string Description => "Releases an allocation: its hours no longer count as booked.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Allocation", Text("The allocation, by id."));
        yield return ("Reason", Text("Why."));
    }
}
