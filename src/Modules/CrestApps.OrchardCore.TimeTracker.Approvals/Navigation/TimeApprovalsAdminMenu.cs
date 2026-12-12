using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Navigation;

/// <summary>
/// Adds My Week and Time Approvals to the Time Tracker menu.
/// </summary>
public sealed class TimeApprovalsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TimeApprovalsAdminMenu(IStringLocalizer<TimeApprovalsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Time Tracker"], tracker => tracker
            .Add(S["My Week"], S["My Week"].PrefixPosition("11"), week => week
                .Id("timeTrackerMyWeek")
                .Action("Week", "TimeApprovals", TimeTrackerConstants.Features.Approvals)
                .Permission(TimeTrackerPermissions.SubmitTime)
                .LocalNav())
            .Add(S["Time Approvals"], S["Time Approvals"].PrefixPosition("30"), approvals => approvals
                .Id("timeTrackerApprovals")
                .Action("Index", "TimeApprovals", TimeTrackerConstants.Features.Approvals)
                .Permission(TimeTrackerPermissions.TrackOwnTime)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
