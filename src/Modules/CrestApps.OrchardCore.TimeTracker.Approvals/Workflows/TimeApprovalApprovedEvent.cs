using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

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
