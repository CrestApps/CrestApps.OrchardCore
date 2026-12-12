using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Rates.Controllers;

/// <summary>
/// Content > Rates > Rate Cards: the list of cards, the editor with its role by stage grid, and the copy, activate,
/// retire and delete actions.
/// </summary>
[Admin]
public sealed class RateCardsController : CatalogAdminController<RateCard>
{
    private readonly IRateCardManager _rateCards;

    public RateCardsController(
        IRateCardManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<RateCard> displayManager,
        INotifier notifier,
        IHtmlLocalizer<RateCardsController> htmlLocalizer,
        IStringLocalizer<RateCardsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
        _rateCards = manager;
    }

    protected override Permission ManagePermission
        => RatesPermissions.ManageRates;

    protected override LocalizedString CreateDisplayName
        => S["Rate card"];

    protected override LocalizedString NewDisplayName
        => S["New rate card"];

    protected override LocalizedHtmlString CreatedNotification
        => H["The rate card has been added as a draft. Activate it to price work."];

    protected override LocalizedHtmlString UpdatedNotification
        => H["The rate card has been updated."];

    protected override LocalizedHtmlString DeletedNotification
        => H["The rate card has been removed."];

    protected override string GetName(RateCard entry)
        => entry?.Name;

    // "Add Rate Card" on an account's page opens the editor with the card already for that account.
    protected override Task<bool> InitializeNewAsync(RateCard model)
    {
        if (Request.Query["accountId"].ToString() is { Length: > 0 } accountId)
        {
            model.ScopeKind = RatesConstants.ScopeKinds.Party;
            model.Scope = new RecordRef(PartyKinds.Account, accountId);
        }

        return Task.FromResult(true);
    }

    // Active first, then drafts, then retired; the latest start first within each.
    protected override IEnumerable<RateCard> OrderAll(IEnumerable<RateCard> entries)
        => entries
            .OrderBy(card => card.Status switch { RateCardStatus.Active => 0, RateCardStatus.Draft => 1, _ => 2 })
            .ThenBy(card => card.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenByDescending(card => card.EffectiveFrom);

    // An active card is retired rather than deleted, and a card something uses is kept.
    protected override async Task<bool> CanDeleteAsync(RateCard model)
    {
        if (model.Status == RateCardStatus.Active)
        {
            await Notifier.ErrorAsync(H["An active card can't be deleted: retire it instead."]);

            return false;
        }

        if (await _rateCards.GetUsagesAsync(model, HttpContext.RequestAborted) is { Count: > 0 } uses)
        {
            await Notifier.ErrorAsync(H["It is in use and can't be removed: {0}.", string.Join(", ", uses)]);

            return false;
        }

        return true;
    }

    [Admin("rates/cards", "RateCardsIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    [Admin("rates/cards/create", "RateCardsCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("rates/cards/create", "RateCardsCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    [Admin("rates/cards/edit/{id}", "RateCardsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("rates/cards/edit/{id}", "RateCardsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    [HttpPost]
    [Admin("rates/cards/delete/{id}", "RateCardsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);

    [HttpPost]
    [Admin("rates/cards/copy/{id}", "RateCardsCopy")]
    public async Task<IActionResult> Copy(string id)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (string.IsNullOrEmpty(id) || await _rateCards.FindByIdAsync(id, HttpContext.RequestAborted) is not { } card)
        {
            return NotFound();
        }

        var copy = await _rateCards.CopyAsync(card, S["{0} (copy)", card.Name], HttpContext.RequestAborted);

        await Notifier.SuccessAsync(H["The copy is a draft: change its dates or rates, then activate it."]);

        return RedirectToAction(nameof(Edit), new { id = copy.ItemId });
    }

    [HttpPost]
    [Admin("rates/cards/activate/{id}", "RateCardsActivate")]
    public Task<IActionResult> Activate(string id)
        => MoveAsync(id, activate: true);

    [HttpPost]
    [Admin("rates/cards/retire/{id}", "RateCardsRetire")]
    public Task<IActionResult> Retire(string id)
        => MoveAsync(id, activate: false);

    private async Task<IActionResult> MoveAsync(string id, bool activate)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (string.IsNullOrEmpty(id) || await _rateCards.FindByIdAsync(id, HttpContext.RequestAborted) is not { } card)
        {
            return NotFound();
        }

        var errors = activate
            ? await _rateCards.ActivateAsync(card, HttpContext.RequestAborted)
            : await _rateCards.RetireAsync(card, HttpContext.RequestAborted);

        if (errors.Count > 0)
        {
            await Notifier.ErrorAsync(H["{0}", string.Join(" ", errors)]);
        }
        else
        {
            await Notifier.SuccessAsync(activate ? H["The rate card is active."] : H["The rate card is retired."]);
        }

        return RedirectToAction(nameof(Index));
    }
}
