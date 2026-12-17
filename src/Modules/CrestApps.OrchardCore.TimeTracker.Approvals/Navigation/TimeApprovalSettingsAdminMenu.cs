using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Navigation;

/// <summary>
/// Adds <b>Settings &gt; Time Approval</b>, with Payroll on.
/// </summary>
public sealed class TimeApprovalSettingsAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _routeValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", TimeTrackerConstants.ApprovalSettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalSettingsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TimeApprovalSettingsAdminMenu(IStringLocalizer<TimeApprovalSettingsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Settings"], settings => settings
            .Add(S["Time approval"], S["Time approval"].PrefixPosition(), approval => approval
                .Id("timeApprovalSettings")
                .Action("Index", "Admin", _routeValues)
                .Permission(TimeTrackerPermissions.ManageTimeTrackerSettings)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
