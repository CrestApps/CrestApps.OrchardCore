using CrestApps.OrchardCore.Commerce;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Navigation;

/// <summary>
/// Adds Payment authorizations to the customer's account menu, which only a site with Commerce shows.
/// </summary>
internal sealed class PaymentAuthorizationsAccountMenu : NamedNavigationProvider
{
    internal readonly IStringLocalizer S;

    public PaymentAuthorizationsAccountMenu(IStringLocalizer<PaymentAuthorizationsAccountMenu> stringLocalizer)
        : base(CommerceConstants.Account.MenuName)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Payment authorizations"], "41", authorizations => authorizations
            .Id("account-payment-authorizations")
            .AddClass("fa-solid fa-file-signature")
            .Url(PaymentAuthorizationsConstants.MyAuthorizationsPath)
            .Permission(PaymentAuthorizationsPermissions.ManageOwnPaymentAuthorizations));

        return ValueTask.CompletedTask;
    }
}
