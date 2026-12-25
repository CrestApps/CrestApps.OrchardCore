using System.Globalization;
using System.Reflection;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

/// <summary>
/// An event of time approval: no settings, one outcome. Its input is ApprovalId, UserId, UserName, StaffMemberId,
/// PeriodStart, PeriodEnd, Status, TotalMinutes, BillableMinutes, Action and Actor.
/// </summary>
public abstract class TimeApprovalEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected TimeApprovalEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Time tracker"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>
/// Starts on every change of a time approval: submitted, recalled, approved, sent back, posted or corrected.
/// </summary>
public sealed class TimeApprovalChangedEvent : TimeApprovalEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalChangedEvent"/> class.
    /// </summary>
    public TimeApprovalChangedEvent(IStringLocalizer<TimeApprovalChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(TimeApprovalChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Time Approval Changed"];
}

/// <summary>
/// Starts when a person's period of time is submitted for approval.
/// </summary>
public sealed class TimeApprovalSubmittedEvent : TimeApprovalEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalSubmittedEvent"/> class.
    /// </summary>
    public TimeApprovalSubmittedEvent(IStringLocalizer<TimeApprovalSubmittedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(TimeApprovalSubmittedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Time Approval Submitted"];
}

/// <summary>
/// Starts when a person's period of time is approved.
/// </summary>
public sealed class TimeApprovalApprovedEvent : TimeApprovalEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalApprovedEvent"/> class.
    /// </summary>
    public TimeApprovalApprovedEvent(IStringLocalizer<TimeApprovalApprovedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(TimeApprovalApprovedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Time Approval Approved"];
}

/// <summary>
/// Starts when a person's period of time is sent back.
/// </summary>
public sealed class TimeApprovalRejectedEvent : TimeApprovalEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalRejectedEvent"/> class.
    /// </summary>
    public TimeApprovalRejectedEvent(IStringLocalizer<TimeApprovalRejectedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(TimeApprovalRejectedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Time Approval Rejected"];
}

/// <summary>
/// Starts when a submitted or approved period of time is recalled.
/// </summary>
public sealed class TimeApprovalRecalledEvent : TimeApprovalEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalRecalledEvent"/> class.
    /// </summary>
    public TimeApprovalRecalledEvent(IStringLocalizer<TimeApprovalRecalledEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(TimeApprovalRecalledEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Time Approval Recalled"];
}

/// <summary>
/// Starts when an approved period's billable time is posted.
/// </summary>
public sealed class TimeApprovalPostedEvent : TimeApprovalEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalPostedEvent"/> class.
    /// </summary>
    public TimeApprovalPostedEvent(IStringLocalizer<TimeApprovalPostedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(TimeApprovalPostedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Time Approval Posted"];
}

/// <summary>
/// Starts for each entry of an approved period when it is posted. Input: ApprovalId, EntryId, UserId, StageId,
/// WorkRoleId, ChargedTo, BilledMinutes and BillableItemId.
/// </summary>
public sealed class TimeEntryPostedEvent : TimeApprovalEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeEntryPostedEvent"/> class.
    /// </summary>
    public TimeEntryPostedEvent(IStringLocalizer<TimeEntryPostedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(TimeEntryPostedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Time Entry Posted"];
}

/// <summary>
/// A task of time approval whose settings are Liquid strings.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public abstract class TimeApprovalTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalTaskActivity{TActivity}"/> class.
    /// </summary>
    protected TimeApprovalTaskActivity(IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer stringLocalizer)
    {
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Time tracker"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Failed"])];

    /// <summary>
    /// Evaluates a Liquid setting.
    /// </summary>
    /// <param name="expression">The setting.</param>
    /// <param name="workflowContext">The workflow.</param>
    /// <returns>The trimmed value, or <see langword="null"/> when empty.</returns>
    protected async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var value = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }
}

/// <summary>
/// Submits the period of a day of a person's time for approval.
/// </summary>
public sealed class SubmitTimeApprovalTask : TimeApprovalTaskActivity<SubmitTimeApprovalTask>
{
    private readonly ITimeApprovalService _approvals;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubmitTimeApprovalTask"/> class.
    /// </summary>
    public SubmitTimeApprovalTask(ITimeApprovalService approvals, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SubmitTimeApprovalTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _approvals = approvals;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Submit Time Approval"];

    /// <summary>
    /// Gets or sets the person, by user id (Liquid).
    /// </summary>
    public string UserId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets a day of the period, as yyyy-MM-dd in the person's time zone (Liquid).
    /// </summary>
    public string Date
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var userId = await EvaluateAsync(UserId, workflowContext);

        if (userId is null || !DateOnly.TryParseExact(await EvaluateAsync(Date, workflowContext), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return Outcome("Failed");
        }

        var result = await _approvals.SubmitAsync(userId, date, null);

        workflowContext.LastResult = result.Succeeded ? result.Approval.ItemId : string.Join(" ", result.Errors);

        return Outcome(result.Succeeded ? "Done" : "Failed");
    }
}

/// <summary>
/// Recalls a submitted or approved time approval.
/// </summary>
public sealed class RecallTimeApprovalTask : TimeApprovalTaskActivity<RecallTimeApprovalTask>
{
    private readonly ITimeApprovalService _approvals;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecallTimeApprovalTask"/> class.
    /// </summary>
    public RecallTimeApprovalTask(ITimeApprovalService approvals, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<RecallTimeApprovalTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _approvals = approvals;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Recall Time Approval"];

    /// <summary>
    /// Gets or sets the approval, by id (Liquid).
    /// </summary>
    public string ApprovalId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets why (Liquid).
    /// </summary>
    public string Reason
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var result = await _approvals.RecallAsync(await EvaluateAsync(ApprovalId, workflowContext), S["Workflow"], await EvaluateAsync(Reason, workflowContext));

        workflowContext.LastResult = result.Succeeded ? result.Approval.ItemId : result.Code;

        return Outcome(result.Succeeded ? "Done" : "Failed");
    }
}

/// <summary>
/// Posts an approved time approval again, such as after posting failed.
/// </summary>
public sealed class PostTimeApprovalTask : TimeApprovalTaskActivity<PostTimeApprovalTask>
{
    private readonly IEnumerable<ITimeEntryPostingService> _posting;

    /// <summary>
    /// Initializes a new instance of the <see cref="PostTimeApprovalTask"/> class.
    /// </summary>
    public PostTimeApprovalTask(IEnumerable<ITimeEntryPostingService> posting, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<PostTimeApprovalTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _posting = posting;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Post Time Approval"];

    /// <summary>
    /// Gets or sets the approval, by id (Liquid).
    /// </summary>
    public string ApprovalId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var approvalId = await EvaluateAsync(ApprovalId, workflowContext);

        if (approvalId is null || !_posting.Any())
        {
            return Outcome("Failed");
        }

        foreach (var posting in _posting)
        {
            var result = await posting.PostAsync(approvalId);

            if (!result.Succeeded)
            {
                workflowContext.LastResult = result.Code;

                return Outcome("Failed");
            }
        }

        workflowContext.LastResult = approvalId;

        return Outcome("Done");
    }
}

/// <summary>
/// Starts the time approval events after each change is saved.
/// </summary>
internal sealed class TimeApprovalWorkflowObserver : ITimeApprovalObserver
{
    public Task OnChangedAsync(string action, TimeApproval approval, string actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(approval);

        var input = new Dictionary<string, object>
        {
            ["ApprovalId"] = approval.ItemId,
            ["UserId"] = approval.UserId,
            ["UserName"] = approval.UserName,
            ["StaffMemberId"] = approval.StaffMemberId,
            ["PeriodStart"] = approval.PeriodStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["PeriodEnd"] = approval.PeriodEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["Status"] = approval.Status.ToString(),
            ["TotalMinutes"] = approval.TotalMinutes,
            ["BillableMinutes"] = approval.BillableMinutes,
            ["Action"] = action,
            ["Actor"] = actor,
        };
        var specific = action switch
        {
            TimeApprovalActions.Submitted => nameof(TimeApprovalSubmittedEvent),
            TimeApprovalActions.Approved => nameof(TimeApprovalApprovedEvent),
            TimeApprovalActions.Rejected => nameof(TimeApprovalRejectedEvent),
            TimeApprovalActions.Recalled => nameof(TimeApprovalRecalledEvent),
            TimeApprovalActions.Posted => nameof(TimeApprovalPostedEvent),
            _ => null,
        };
        var approvalId = approval.ItemId;

        ShellScope.AddDeferredTask(async scope =>
        {
            var workflows = scope.ServiceProvider.GetRequiredService<IWorkflowManager>();

            if (specific is not null)
            {
                await workflows.TriggerEventAsync(specific, input, approvalId);
            }

            await workflows.TriggerEventAsync(nameof(TimeApprovalChangedEvent), input, approvalId);
        });

        return Task.CompletedTask;
    }

    public Task OnEntryPostedAsync(TimeApproval approval, TimeEntry entry, int billedMinutes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(approval);
        ArgumentNullException.ThrowIfNull(entry);

        var input = new Dictionary<string, object>
        {
            ["ApprovalId"] = approval.ItemId,
            ["EntryId"] = entry.ItemId,
            ["UserId"] = entry.UserId,
            ["StageId"] = entry.StageId,
            ["WorkRoleId"] = entry.WorkRoleId,
            ["ChargedTo"] = entry.ChargedTo.IsEmpty ? null : entry.ChargedTo.ToString(),
            ["BilledMinutes"] = billedMinutes,
            ["BillableItemId"] = entry.PostedBillableItemId,
        };
        var entryId = entry.ItemId;

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(nameof(TimeEntryPostedEvent), input, entryId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Shows a time approval event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class TimeApprovalEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : TimeApprovalEventActivity
{
}

/// <summary>
/// Shows and edits a time approval task: the settings the task and <see cref="TimeApprovalTaskViewModel"/> share by name.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public sealed class TimeApprovalTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, TimeApprovalTaskViewModel>
    where TActivity : TaskActivity
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<TimeApprovalTaskDisplayDriver<TActivity>>("Settings");

    private static readonly PropertyInfo[] _modelProperties = typeof(TimeApprovalTaskViewModel).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalTaskDisplayDriver{TActivity}"/> class.
    /// </summary>
    public TimeApprovalTaskDisplayDriver(IStringLocalizer<TimeApprovalTaskDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<TimeApprovalTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(TActivity activity, TimeApprovalTaskViewModel model)
    {
        foreach (var property in _modelProperties)
        {
            if (typeof(TActivity).GetProperty(property.Name, typeof(string)) is { } source)
            {
                property.SetValue(model, source.GetValue(activity));
            }
        }
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(TimeApprovalTaskViewModel model, TActivity activity)
    {
        foreach (var property in _modelProperties)
        {
            if (typeof(TActivity).GetProperty(property.Name, typeof(string)) is { CanWrite: true } target)
            {
                target.SetValue(activity, property.GetValue(model));
            }
        }
    }
}

/// <summary>
/// The settings of the time approval tasks; each task uses the ones it has.
/// </summary>
public class TimeApprovalTaskViewModel
{
    /// <summary>Gets or sets the person, by user id.</summary>
    public string UserId { get; set; }

    /// <summary>Gets or sets a day of the period, yyyy-MM-dd.</summary>
    public string Date { get; set; }

    /// <summary>Gets or sets the approval, by id.</summary>
    public string ApprovalId { get; set; }

    /// <summary>Gets or sets why.</summary>
    public string Reason { get; set; }
}

/// <summary>
/// Describes a time approval event.
/// </summary>
internal abstract class TimeApprovalEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Time Tracker";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class TimeApprovalChangedEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeApprovalChangedEvent);

    protected override string DisplayText => "Time Approval Changed";

    protected override string Description => "Starts on every change of a time approval. Input: ApprovalId, UserId, UserName, StaffMemberId, PeriodStart, PeriodEnd, Status, TotalMinutes, BillableMinutes, Action (Submitted, Recalled, Approved, Rejected, Posted or Reversed) and Actor.";
}

internal sealed class TimeApprovalSubmittedEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeApprovalSubmittedEvent);

    protected override string DisplayText => "Time Approval Submitted";

    protected override string Description => "Starts when a person's period of time is submitted for approval. Input as Time Approval Changed.";
}

internal sealed class TimeApprovalApprovedEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeApprovalApprovedEvent);

    protected override string DisplayText => "Time Approval Approved";

    protected override string Description => "Starts when a person's period of time is approved. Input as Time Approval Changed.";
}

internal sealed class TimeApprovalRejectedEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeApprovalRejectedEvent);

    protected override string DisplayText => "Time Approval Rejected";

    protected override string Description => "Starts when a person's period of time is sent back. Input as Time Approval Changed.";
}

internal sealed class TimeApprovalRecalledEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeApprovalRecalledEvent);

    protected override string DisplayText => "Time Approval Recalled";

    protected override string Description => "Starts when a submitted or approved period of time is recalled. Input as Time Approval Changed.";
}

internal sealed class TimeApprovalPostedEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeApprovalPostedEvent);

    protected override string DisplayText => "Time Approval Posted";

    protected override string Description => "Starts when an approved period's billable time is posted. Input as Time Approval Changed.";
}

internal sealed class TimeEntryPostedEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeEntryPostedEvent);

    protected override string DisplayText => "Time Entry Posted";

    protected override string Description => "Starts for each entry of an approved period when it is posted. Input: ApprovalId, EntryId, UserId, StageId, WorkRoleId, ChargedTo, BilledMinutes and BillableItemId.";
}

internal sealed class SubmitTimeApprovalTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(SubmitTimeApprovalTask);

    protected override string DisplayText => "Submit Time Approval";

    protected override string Description => "Submits the period of a day of a person's time for approval.";

    protected override string Category => "Time Tracker";

    protected override IEnumerable<string> Outcomes => ["Done", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("UserId", WorkflowActivitySchemaBuilders.String("The person, by user id. A plain string that supports Liquid."));
        yield return ("Date", WorkflowActivitySchemaBuilders.String("A day of the period, yyyy-MM-dd in the person's time zone. A plain string that supports Liquid."));
    }
}

internal sealed class RecallTimeApprovalTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(RecallTimeApprovalTask);

    protected override string DisplayText => "Recall Time Approval";

    protected override string Description => "Recalls a submitted or approved time approval; refused once one of its billable items is on an invoice.";

    protected override string Category => "Time Tracker";

    protected override IEnumerable<string> Outcomes => ["Done", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("ApprovalId", WorkflowActivitySchemaBuilders.String("The time approval's id. A plain string that supports Liquid."));
        yield return ("Reason", WorkflowActivitySchemaBuilders.String("Why it is recalled. A plain string that supports Liquid."));
    }
}

internal sealed class PostTimeApprovalTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(PostTimeApprovalTask);

    protected override string DisplayText => "Post Time Approval";

    protected override string Description => "Posts an approved time approval again, such as after posting failed. Posting again changes nothing that is posted.";

    protected override string Category => "Time Tracker";

    protected override IEnumerable<string> Outcomes => ["Done", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("ApprovalId", WorkflowActivitySchemaBuilders.String("The time approval's id. A plain string that supports Liquid."));
    }
}
