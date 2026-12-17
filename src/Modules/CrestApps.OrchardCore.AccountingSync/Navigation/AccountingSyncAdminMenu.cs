using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.AccountingSync.Navigation;

internal sealed class AccountingSyncAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _settingsRouteValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", AccountingSyncConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    public AccountingSyncAdminMenu(IStringLocalizer<AccountingSyncAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Commerce"], commerce => commerce
                .Add(S["Accounting sync"], S["Accounting sync"].PrefixPosition(), accounting => accounting
                    .Id("accountingSync")
                    .Add(S["Sync log"], S["Sync log"].PrefixPosition("1"), log => log
                        .Id("accountingSyncLog")
                        .Action("Index", "AccountingSyncLog", AccountingSyncConstants.Features.AccountingSync)
                        .Permission(AccountingSyncPermissions.ViewAccountingSyncLog)
                        .LocalNav())
                    .Add(S["Mappings"], S["Mappings"].PrefixPosition("2"), mappings => mappings
                        .Id("accountingMappings")
                        .Action("Index", "AccountingMappings", AccountingSyncConstants.Features.AccountingSync)
                        .Permission(AccountingSyncPermissions.ManageAccountingSync)
                        .LocalNav())))
            .Add(S["Settings"], settings => settings
                .Add(S["Integrations"], S["Integrations"].PrefixPosition(), integrations => integrations
                    .Id("integrationsSettings")
                    .Add(S["Accounting"], S["Accounting"].PrefixPosition(), accounting => accounting
                        .Id("accountingSettings")
                        .Action("Index", "Admin", _settingsRouteValues)
                        .Permission(AccountingSyncPermissions.ManageIntegrations)
                        .LocalNav())));

        return ValueTask.CompletedTask;
    }
}
