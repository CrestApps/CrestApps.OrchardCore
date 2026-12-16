using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Rates.ViewModels;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Rates.Controllers;

/// <summary>
/// Content > Rates > Rate Preview: what an hour of work is billed (and, for people who may see costs, what it costs)
/// for a role, a stage, an account and a day, and which card decided.
/// </summary>
[Admin]
public sealed class RatePreviewController : Controller
{
    // The accounts listed when Accounts' search isn't there to pick from; the picker searches every account otherwise.
    private const int Choices = 200;
    private const string AccountSearchRouteName = "CrestApps.Accounts.Search";

    private readonly IAuthorizationService _authorizationService;
    private readonly IRateResolver _resolver;
    private readonly IRateCardManager _rateCards;
    private readonly WorkRoleStore _workRoles;
    private readonly ITimeStageManager _stages;
    private readonly IEnumerable<IRateScopeProvider> _scopeProviders;
    private readonly IProductCurrencyProvider _currencies;
    private readonly ILocalClock _localClock;

    public RatePreviewController(
        IAuthorizationService authorizationService,
        IRateResolver resolver,
        IRateCardManager rateCards,
        WorkRoleStore workRoles,
        ITimeStageManager stages,
        IEnumerable<IRateScopeProvider> scopeProviders,
        IEnumerable<IProductCurrencyProvider> currencies,
        ILocalClock localClock)
    {
        _authorizationService = authorizationService;
        _resolver = resolver;
        _rateCards = rateCards;
        _workRoles = workRoles;
        _stages = stages;
        _scopeProviders = scopeProviders;

        // The managed currencies come from Products, when it is on.
        _currencies = currencies.LastOrDefault();
        _localClock = localClock;
    }

    [Admin("rates/preview", "RatesPreview")]
    public async Task<IActionResult> Index(RatePreviewViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, RatesPermissions.ViewBillRates))
        {
            return Forbid();
        }

        var cancellationToken = HttpContext.RequestAborted;

        model.CanViewCost = await _authorizationService.AuthorizeAsync(User, RatesPermissions.ViewCostRates);
        model.WorkRoles = (await _workRoles.ListAsync(activeOnly: true, cancellationToken))
            .Select(role => new SelectListItem(role.Name, role.ItemId))
            .ToList();
        model.Stages = (await _stages.GetAllAsync(cancellationToken))
            .Where(stage => stage.Enabled)
            .OrderBy(stage => stage.Position)
            .Select(stage => new SelectListItem(stage.Name, stage.ItemId))
            .ToList();

        if (_scopeProviders.FirstOrDefault(provider => string.Equals(provider.ScopeKind, RatesConstants.ScopeKinds.Party, StringComparison.OrdinalIgnoreCase)) is { } parties)
        {
            model.AccountSearchUrl = Url.RouteUrl(AccountSearchRouteName);

            if (model.AccountSearchUrl is null)
            {
                model.Accounts = (await parties.SearchAsync(null, Choices, cancellationToken))
                    .Select(choice => new SelectListItem(choice.DisplayText, choice.Scope.Id))
                    .ToList();
            }
            else if (!string.IsNullOrEmpty(model.AccountId))
            {
                model.AccountName = await parties.GetDisplayTextAsync(new RecordRef(PartyKinds.Account, model.AccountId), cancellationToken) ?? model.AccountId;
            }
        }

        model.Currencies = await _currencies.GetSelectListAsync(model.Currency, cancellationToken);

        if (model.Date is null)
        {
            // A first visit offers today, in the user's time zone, and waits for Preview.
            model.Date = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

            return View(model);
        }

        var result = await _resolver.ResolveAsync(new RateRequest
        {
            Date = model.Date,
            WorkRoleId = string.IsNullOrEmpty(model.WorkRoleId) ? null : model.WorkRoleId,
            TimeStageId = string.IsNullOrEmpty(model.StageId) ? null : model.StageId,
            Party = string.IsNullOrEmpty(model.AccountId) ? default : new RecordRef(PartyKinds.Account, model.AccountId),
            Currency = string.IsNullOrWhiteSpace(model.Currency) ? null : model.Currency.Trim().ToUpperInvariant(),
            StaffMemberId = model.CanViewCost && !string.IsNullOrEmpty(model.StaffMemberId) ? model.StaffMemberId : null,
        }, cancellationToken);

        // The cost of a person's hour is private: only people who may see costs get it, whatever was asked.
        model.Result = model.CanViewCost ? result : result.WithoutCost();
        model.SourceCardName = await NameAsync(result.SourceCardId, cancellationToken);
        model.BaseCardName = await NameAsync(result.BaseCardId, cancellationToken);

        return View(model);
    }

    private async Task<string> NameAsync(string cardId, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(cardId) ? null : (await _rateCards.FindByIdAsync(cardId, cancellationToken))?.Name ?? cardId;
}
