using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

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
