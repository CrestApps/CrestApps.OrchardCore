using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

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
