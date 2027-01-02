using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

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
