using CrestApps.OrchardCore.Projects.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// The names people see for the states of projects, tasks and change orders, so no page shows an enum name such as
/// "InProgress". Views inject <c>IStringLocalizer&lt;ProjectStatusNames&gt;</c> and pass it in.
/// </summary>
internal sealed class ProjectStatusNames
{
    private ProjectStatusNames()
    {
    }

    /// <summary>
    /// Names a project's state, in sentence case, for badges and sentences.
    /// </summary>
    public static LocalizedString Of(IStringLocalizer S, ProjectStatus status)
        => status switch
        {
            ProjectStatus.Active => S["Active"],
            ProjectStatus.OnHold => S["On hold"],
            ProjectStatus.Completed => S["Completed"],
            ProjectStatus.Closed => S["Closed"],
            ProjectStatus.Cancelled => S["Cancelled"],
            _ => S["Planning"],
        };

    /// <summary>
    /// Names a task's state, in sentence case, for badges and sentences.
    /// </summary>
    public static LocalizedString Of(IStringLocalizer S, ProjectTaskStatus status)
        => status switch
        {
            ProjectTaskStatus.InProgress => S["In progress"],
            ProjectTaskStatus.Blocked => S["Blocked"],
            ProjectTaskStatus.Completed => S["Completed"],
            ProjectTaskStatus.Cancelled => S["Cancelled"],
            _ => S["Not started"],
        };

    /// <summary>
    /// Names a change order's state, in sentence case, for badges and sentences.
    /// </summary>
    public static LocalizedString Of(IStringLocalizer S, ChangeOrderStatus status)
        => status switch
        {
            ChangeOrderStatus.Submitted => S["Waiting for approval"],
            ChangeOrderStatus.Approved => S["Approved"],
            ChangeOrderStatus.Applied => S["Applied"],
            ChangeOrderStatus.Rejected => S["Rejected"],
            _ => S["Draft"],
        };

    /// <summary>
    /// The Title Case label of the menu item that moves a project to a state.
    /// </summary>
    public static LocalizedString MoveTo(IStringLocalizer S, ProjectStatus status)
        => status switch
        {
            ProjectStatus.Active => S["Make active"],
            ProjectStatus.OnHold => S["Put on hold"],
            ProjectStatus.Completed => S["Mark completed"],
            ProjectStatus.Closed => S["Close"],
            ProjectStatus.Cancelled => S["Cancel project"],
            _ => S["Back to planning"],
        };

    /// <summary>
    /// The Title Case label of the menu item that moves a task to a state.
    /// </summary>
    public static LocalizedString MarkAs(IStringLocalizer S, ProjectTaskStatus status)
        => status switch
        {
            ProjectTaskStatus.InProgress => S["Mark in progress"],
            ProjectTaskStatus.Blocked => S["Mark blocked"],
            ProjectTaskStatus.Completed => S["Mark completed"],
            ProjectTaskStatus.Cancelled => S["Mark cancelled"],
            _ => S["Mark not started"],
        };
}
