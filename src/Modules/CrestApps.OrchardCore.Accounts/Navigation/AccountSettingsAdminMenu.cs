using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Accounts.Navigation;

/// <summary>
/// Settings > Accounts.
/// </summary>
internal sealed class AccountSettingsAdminMenu : AdminNavigationProvider
{
    public const string GroupId = "accounts";

    private static readonly RouteValueDictionary _routeValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", GroupId },
    };

    internal readonly IStringLocalizer S;

    public AccountSettingsAdminMenu(IStringLocalizer<AccountSettingsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Settings"], settings => settings
            .Add(S["Accounts"], S["Accounts"].PrefixPosition(), accounts => accounts
                .Id("accountSettings")
                .Action("Index", "Admin", _routeValues)
                .Permission(AccountsPermissions.ManageAccountSettings)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
