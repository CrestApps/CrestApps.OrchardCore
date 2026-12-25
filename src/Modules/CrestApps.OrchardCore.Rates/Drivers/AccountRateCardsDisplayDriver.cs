using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Rates.ViewModels;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Rates.Drivers;

/// <summary>
/// The Rate Cards card in the Service tab of an account's page: the cards that price work for the account, for
/// people who may see bill rates.
/// </summary>
internal sealed class AccountRateCardsDisplayDriver : ContentDisplayDriver
{
    private readonly IRateCardManager _rateCards;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AccountRateCardsDisplayDriver(
        IRateCardManager rateCards,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor)
    {
        _rateCards = rateCards;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    public override bool CanHandleModel(ContentItem contentItem)
        => contentItem.Has<AccountPart>();

    public override async Task<IDisplayResult> DisplayAsync(ContentItem contentItem, BuildDisplayContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (context.DisplayType != OrchardCoreConstants.DisplayType.DetailAdmin || !await _authorizationService.AuthorizeAsync(user, RatesPermissions.ViewBillRates))
        {
            return null;
        }

        var canManage = await _authorizationService.AuthorizeAsync(user, RatesPermissions.ManageRates);

        return Initialize<AccountRateCardsViewModel>("AccountRateCards", async model =>
        {
            var cancellationToken = _httpContextAccessor.HttpContext?.RequestAborted ?? default;
            var cards = await _rateCards.ListByScopeAsync(RatesConstants.ScopeKinds.Party, new RecordRef(PartyKinds.Account, contentItem.ContentItemId), cancellationToken);

            model.AccountId = contentItem.ContentItemId;
            model.CanManage = canManage;
            model.Cards = [.. cards
                .OrderBy(card => card.Status switch { RateCardStatus.Active => 0, RateCardStatus.Draft => 1, _ => 2 })
                .ThenByDescending(card => card.EffectiveFrom)];
        }).Location(OrchardCoreConstants.DisplayType.DetailAdmin, AccountPageTabs.Location(AccountPageTabs.Service, "4"));
    }
}
