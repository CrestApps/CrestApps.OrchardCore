using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Rates.ViewModels;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Rates.Controllers;

/// <summary>
/// Content > Rates > Rate Preview: what an hour of work is billed (and, for people who may see costs, what it costs)
/// for a role, a stage, an account and a day, and which card decided.
/// </summary>
[Admin]
public sealed class RatePreviewController : Controller
{
    private const int Choices = 200;

    private readonly IAuthorizationService _authorizationService;
    private readonly IRateResolver _resolver;
    private readonly IRateCardManager _rateCards;
    private readonly WorkRoleStore _workRoles;
    private readonly ITimeStageManager _stages;
    private readonly IStaffDirectory _staff;
    private readonly IEnumerable<IRateScopeProvider> _scopeProviders;

    public RatePreviewController(
        IAuthorizationService authorizationService,
        IRateResolver resolver,
        IRateCardManager rateCards,
        WorkRoleStore workRoles,
        ITimeStageManager stages,
        IStaffDirectory staff,
        IEnumerable<IRateScopeProvider> scopeProviders)
    {
        _authorizationService = authorizationService;
        _resolver = resolver;
        _rateCards = rateCards;
        _workRoles = workRoles;
        _stages = stages;
        _staff = staff;
        _scopeProviders = scopeProviders;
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
            model.Accounts = (await parties.SearchAsync(null, Choices, cancellationToken))
                .Select(choice => new SelectListItem(choice.DisplayText, choice.Scope.Id))
                .ToList();
        }

        if (model.CanViewCost)
        {
            model.StaffMembers = (await _staff.SearchAsync(null, take: Choices, cancellationToken: cancellationToken))
                .Select(member => new SelectListItem(member.DisplayName, member.ItemId))
                .ToList();
        }

        if (model.Date is null)
        {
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
