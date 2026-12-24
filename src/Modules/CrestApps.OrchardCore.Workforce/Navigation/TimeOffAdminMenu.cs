using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Workforce.Navigation;

/// <summary>
/// Adds the time-off requests, types, policies, allotments and blackout dates to Workforce > Time Management.
/// </summary>
public sealed class TimeOffAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeOffAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TimeOffAdminMenu(IStringLocalizer<TimeOffAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Workforce"], workforce => workforce
            .Add(S["Time management"], S["Time management"].PrefixPosition("20"), time => time
                .Id("workforceTimeManagement")
                .Add(S["Time-off requests"], S["Time-off requests"].PrefixPosition("20"), timeOff => timeOff
                    .Id("workforceTimeOff")
                    .Action("Index", "TimeOff", WorkforceConstants.Features.Workforce)
                    .Permission(WorkforcePermissions.ApproveTimeOff)
                    .LocalNav())
                .Add(S["Time-off types"], S["Time-off types"].PrefixPosition("60"), types => types
                    .Id("workforceTimeOffTypes")
                    .Action("Index", "TimeOffTypes", WorkforceConstants.Features.Workforce)
                    .Permission(WorkforcePermissions.ManageTimeOffPolicies)
                    .LocalNav())
                .Add(S["Time-off policies"], S["Time-off policies"].PrefixPosition("61"), policies => policies
                    .Id("workforceTimeOffPolicies")
                    .Action("Index", "TimeOffPolicies", WorkforceConstants.Features.Workforce)
                    .Permission(WorkforcePermissions.ManageTimeOffPolicies)
                    .LocalNav())
                .Add(S["Time-off allotments"], S["Time-off allotments"].PrefixPosition("62"), allotments => allotments
                    .Id("workforceTimeOffAllotments")
                    .Action("Index", "TimeOffAllotments", WorkforceConstants.Features.Workforce)
                    .Permission(WorkforcePermissions.ManageTimeOffPolicies)
                    .LocalNav())
                .Add(S["Blackout dates"], S["Blackout dates"].PrefixPosition("63"), blackouts => blackouts
                    .Id("workforceBlackoutDates")
                    .Action("Index", "BlackoutDates", WorkforceConstants.Features.Workforce)
                    .Permission(WorkforcePermissions.ManageTimeOffPolicies)
                    .LocalNav())));

        return ValueTask.CompletedTask;
    }
}
