using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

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
