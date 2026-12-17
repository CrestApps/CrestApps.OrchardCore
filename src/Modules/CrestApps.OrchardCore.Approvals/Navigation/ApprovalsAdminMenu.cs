using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Approvals.Navigation;

/// <summary>
/// Adds Approvals to the admin menu (the requests, the policies, the delegations and the policy simulation) and
/// <b>Settings &gt; Approvals</b>.
/// </summary>
public sealed class ApprovalsAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _settingsRouteValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", ApprovalsConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ApprovalsAdminMenu(IStringLocalizer<ApprovalsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Approvals"], S["Approvals"].PrefixPosition("7"), approvals => approvals
            .Id("approvals")
            .AddClass("approvals")
            .AddClass("icon-class-fa-solid")
            .AddClass("icon-class-fa-stamp")
            .Add(S["Requests"], S["Requests"].PrefixPosition("10"), requests => requests
                .Id("approvalRequests")
                .Action("Index", "ApprovalRequests", ApprovalsConstants.Features.Approvals)
                .LocalNav())
            .Add(S["Policies"], S["Policies"].PrefixPosition("20"), policies => policies
                .Id("approvalPolicies")
                .Action("Index", "ApprovalPolicies", ApprovalsConstants.Features.Approvals)
                .Permission(ApprovalsPermissions.ManageApprovalPolicies)
                .LocalNav())
            .Add(S["Delegations"], S["Delegations"].PrefixPosition("30"), delegations => delegations
                .Id("approvalDelegations")
                .Action("Index", "ApprovalDelegations", ApprovalsConstants.Features.Approvals)
                .Permission(ApprovalsPermissions.ManageApprovalDelegations)
                .LocalNav())
            .Add(S["Policy simulation"], S["Policy simulation"].PrefixPosition("40"), simulation => simulation
                .Id("approvalSimulation")
                .Action("Index", "ApprovalSimulation", ApprovalsConstants.Features.Approvals)
                .Permission(ApprovalsPermissions.ManageApprovalPolicies)
                .LocalNav()));

        builder.Add(S["Settings"], settings => settings
            .Add(S["Approvals"], S["Approvals"].PrefixPosition(), approvals => approvals
                .Id("approvalsSettings")
                .Action("Index", "Admin", _settingsRouteValues)
                .Permission(ApprovalsPermissions.ManageApprovalPolicies)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
