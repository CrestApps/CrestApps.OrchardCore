using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Navigation;

/// <summary>
/// Adds <b>Payment authorizations</b> to the Content menu and to the Settings menu.
/// </summary>
internal sealed class PaymentAuthorizationsAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _settingsRouteValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", PaymentAuthorizationsConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    public PaymentAuthorizationsAdminMenu(IStringLocalizer<PaymentAuthorizationsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        // Any module that charges uses them, so they sit under Content with the other shared records, such as Signature
        // requests and Agreements. The id and position are Orchard's Contents menu's, so the items merge with it.
        builder.Add(S["Content"], NavigationConstants.AdminMenuContentPosition, content => content
            .AddClass("content")
            .Id("content")
            .Add(S["Payment authorizations"], S["Payment authorizations"].PrefixPosition(), authorizations => authorizations
                .Id("paymentAuthorizations")
                .Action("Index", "PaymentAuthorizations", PaymentAuthorizationsConstants.Features.PaymentAuthorizations)
                .Permission(PaymentAuthorizationsPermissions.ViewPaymentAuthorizations)
                .LocalNav()));

        builder.Add(S["Settings"], settings => settings
            .Add(S["Payment authorizations"], S["Payment authorizations"].PrefixPosition(), authorizations => authorizations
                .Id("paymentAuthorizationsSettings")
                .Action("Index", "Admin", _settingsRouteValues)
                .Permission(PaymentAuthorizationsPermissions.ManagePaymentAuthorizations)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
