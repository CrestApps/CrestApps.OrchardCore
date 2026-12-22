using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Banking.BankDebits.Navigation;

/// <summary>
/// Adds the bank debits and their settings to the admin menu.
/// </summary>
public sealed class BankDebitsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitsAdminMenu(IStringLocalizer<BankDebitsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Banking"], S["Banking"].PrefixPosition("6"), banking => banking
                .Id(BankingConstants.AdminMenuId)
                .Add(S["Bank debits"], S["Bank debits"].PrefixPosition("50"), debits => debits
                    .Id("bankDebits")
                    .Action("Index", "BankDebits", BankingConstants.Features.Banking)
                    .Permission(BankDebitsPermissions.ViewBankDebits)
                    .LocalNav()))
            .Add(S["Settings"], settings => settings
                .Add(S["Bank debits"], S["Bank debits"].PrefixPosition(), debits => debits
                    .Id("bankDebitSettings")
                    .Action("Index", "Admin", new RouteValueDictionary { { "area", "OrchardCore.Settings" }, { "groupId", BankDebitsConstants.SettingsGroupId } })
                    .Permission(BankDebitsPermissions.ManageBankDebits)
                    .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
