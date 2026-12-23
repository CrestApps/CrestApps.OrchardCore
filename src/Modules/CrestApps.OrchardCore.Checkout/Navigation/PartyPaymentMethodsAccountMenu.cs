using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Checkout.Navigation;

/// <summary>
/// Adds a payment methods page to the storefront account menu for each party the signed-in person pays for, such as the
/// account they are a billing admin of.
/// </summary>
internal sealed class PartyPaymentMethodsAccountMenu : NamedNavigationProvider
{
    private readonly PartyPaymentMethodsAccess _access;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public PartyPaymentMethodsAccountMenu(
        PartyPaymentMethodsAccess access,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<PartyPaymentMethodsAccountMenu> stringLocalizer)
        : base(CommerceConstants.Account.MenuName)
    {
        _access = access;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    protected override async ValueTask BuildAsync(NavigationBuilder builder)
    {
        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is null)
        {
            return;
        }

        var parties = await _access.ListAsync(httpContext.User, httpContext.RequestAborted);
        var position = 0;

        foreach (var (party, name) in parties)
        {
            // The menu is narrow: a person who pays for one account, as most do, sees a short name; the page's title
            // names the account.
            var text = parties.Count == 1 && party.Kind == PartyKinds.Account
                ? S["Account payment methods"]
                : S["Payment methods for {0}", name];

            builder.Add(text, $"61.{position++}", item => item
                .Id($"party-payment-methods-{party.Kind}-{party.Id}".ToLowerInvariant())
                .AddClass("fa-solid fa-wallet")
                .Action("Index", "PartyPaymentMethods", new { area = CheckoutConstants.Features.Area, kind = party.Kind, id = party.Id }));
        }
    }
}
