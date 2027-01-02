using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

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
