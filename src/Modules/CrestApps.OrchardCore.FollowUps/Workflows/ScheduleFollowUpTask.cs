using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.FollowUps.Workflows;

/// <summary>
/// Starts a follow-up of a kind about a record, on the kind's schedule or one given here. Scheduling again replaces
/// the open follow-up of the same kind about the record. Writes the follow-up id to the output <c>FollowUpId</c>.
/// </summary>
public sealed class ScheduleFollowUpTask : FollowUpTaskActivity<ScheduleFollowUpTask>
{
    private readonly IFollowUpService _followUps;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScheduleFollowUpTask"/> class.
    /// </summary>
    public ScheduleFollowUpTask(
        IFollowUpService followUps,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IWorkflowExpressionEvaluator expressionEvaluator,
        IStringLocalizer<ScheduleFollowUpTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _followUps = followUps;
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
    }

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Schedule Follow-up Task"];

    /// <summary>
    /// Gets or sets the kind of the party the follow-up is for, such as User or Contact (Liquid).
    /// </summary>
    public string RecipientKind
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the id of the party the follow-up is for (Liquid).
    /// </summary>
    public string RecipientId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets when the schedule starts, an ISO 8601 UTC time; now when empty (Liquid).
    /// </summary>
    public string StartUtc
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets a schedule that replaces the kind's, such as <c>2, 5, 10</c>; the kind's when empty (Liquid).
    /// </summary>
    public string Schedule
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc />
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Skipped"]), new Outcome(S["Failed"])];

    /// <inheritdoc />
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var kind = await EvaluateAsync(FollowUpKind, workflowContext);
        var subjectKind = await EvaluateAsync(SubjectKind, workflowContext);
        var subjectId = await EvaluateAsync(SubjectId, workflowContext);

        if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(subjectKind) || string.IsNullOrEmpty(subjectId))
        {
            workflowContext.LastResult = S["A follow-up needs a kind and the kind and id of its record."].Value;

            return Outcome("Failed");
        }

        var start = await EvaluateAsync(StartUtc, workflowContext);
        var anchorUtc = _clock.UtcNow;

        if (start is not null)
        {
            if (!DateTime.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out anchorUtc))
            {
                workflowContext.LastResult = S["The start is not a date and time."].Value;

                return Outcome("Failed");
            }
        }

        IList<TimeSpan> offsets = null;
        var schedule = await EvaluateAsync(Schedule, workflowContext);

        if (schedule is not null)
        {
            if (!FollowUpOffsets.TryParse(schedule, out var parsed))
            {
                workflowContext.LastResult = S["The schedule is not valid."].Value;

                return Outcome("Failed");
            }

            offsets = [.. parsed];
        }

        var recipientKind = await EvaluateAsync(RecipientKind, workflowContext);
        var recipientId = await EvaluateAsync(RecipientId, workflowContext);

        FollowUp followUp;

        try
        {
            followUp = await _followUps.ScheduleAsync(new FollowUpRequest
            {
                Kind = kind,
                Subject = new RecordRef(subjectKind, subjectId),
                AnchorUtc = DateTime.SpecifyKind(anchorUtc, DateTimeKind.Utc),
                Recipient = recipientKind is null || recipientId is null ? default : new PartyRef(recipientKind, recipientId),
                Offsets = offsets,
                CreatedBy = _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier),
            });
        }
        catch (ArgumentException exception)
        {
            workflowContext.LastResult = exception.Message;

            return Outcome("Failed");
        }

        if (followUp is null)
        {
            workflowContext.LastResult = S["The kind of follow-up is turned off or has no steps."].Value;

            return Outcome("Skipped");
        }

        workflowContext.Output["FollowUpId"] = followUp.ItemId;
        workflowContext.LastResult = followUp.ItemId;

        return Outcome("Done");
    }
}
