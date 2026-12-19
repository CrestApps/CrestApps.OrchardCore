using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Users.Drivers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Users.Navigation;

/// <summary>
/// Settings > Security > Session Policy, beside Orchard Core's User Login settings.
/// </summary>
internal sealed class SessionPolicyAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _routeValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", SessionPolicySettingsDisplayDriver.GroupId },
    };

    internal readonly IStringLocalizer S;

    public SessionPolicyAdminMenu(IStringLocalizer<SessionPolicyAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Settings"], settings => settings
            .Add(S["Security"], S["Security"].PrefixPosition(), security => security
                .Add(S["Session policy"], S["Session policy"].PrefixPosition(), policy => policy
                    .Id("sessionPolicy")
                    .Action("Index", "Admin", _routeValues)
                    .Permission(UserPermissions.ManageSessionPolicy)
                    .LocalNav())));

        return ValueTask.CompletedTask;
    }
}
