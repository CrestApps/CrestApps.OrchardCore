using System.Security.Claims;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Navigation;

/// <summary>
/// Links the bank accounts of the parties a person pays for, themselves included, in the storefront account menu.
/// </summary>
internal sealed class PartyBankAccountsAccountMenu : NamedNavigationProvider
{
    private readonly PartyPaymentMethodsAccess _access;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PartyBankAccountsAccountMenu"/> class.
    /// </summary>
    /// <param name="access">Lists the parties the person pays for.</param>
    /// <param name="httpContextAccessor">Says who is signed in.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public PartyBankAccountsAccountMenu(
        PartyPaymentMethodsAccess access,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<PartyBankAccountsAccountMenu> stringLocalizer)
        : base(CommerceConstants.Account.MenuName)
    {
        _access = access;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override async ValueTask BuildAsync(NavigationBuilder builder)
    {
        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId)
        {
            return;
        }

        var parties = await _access.ListAsync(httpContext.User, httpContext.RequestAborted);
        var position = 0;

        if (!(await _access.FindAsync(httpContext.User, PartyKinds.User, userId, httpContext.RequestAborted)).IsEmpty)
        {
            Add(builder, S["Your bank accounts"], new PartyRef(PartyKinds.User, userId), position++);
        }

        foreach (var (party, name) in parties)
        {
            Add(
                builder,
                parties.Count == 1 && party.Kind == PartyKinds.Account ? S["Account bank accounts"] : S["Bank accounts of {0}", name],
                party,
                position++);
        }
    }

    private static void Add(NavigationBuilder builder, LocalizedString text, PartyRef party, int position)
        => builder.Add(text, $"62.{position}", item => item
            .Id($"party-bank-accounts-{party.Kind}-{party.Id}".ToLowerInvariant())
            .AddClass("fa-solid fa-building-columns")
            .Action("Index", "PartyBankAccounts", new { area = CheckoutBankDebitsConstants.Features.Area, kind = party.Kind, id = party.Id }));
}
