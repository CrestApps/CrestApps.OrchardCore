using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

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
