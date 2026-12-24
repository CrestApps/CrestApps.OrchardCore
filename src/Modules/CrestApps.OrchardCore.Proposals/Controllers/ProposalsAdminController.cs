using System.Security.Claims;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Proposals.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Proposals.Controllers;

/// <summary>
/// What staff do with proposals beside their estimates: finish a conversion, close a signed one that can't be converted, and
/// make a renewal proposal.
/// </summary>
[Admin]
public sealed class ProposalsAdminController : Controller
{
    private readonly IProposalConversionService _conversions;
    private readonly IProposalRenewalService _renewals;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProposalsAdminController"/> class.
    /// </summary>
    public ProposalsAdminController(
        IProposalConversionService conversions,
        IProposalRenewalService renewals,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<ProposalsAdminController> htmlLocalizer)
    {
        _conversions = conversions;
        _renewals = renewals;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Tries the conversion of a signed proposal again.
    /// </summary>
    [HttpPost]
    [Admin("proposals/convert/{id}", "ProposalsConvert")]
    public async Task<IActionResult> Convert(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates))
        {
            return Forbid();
        }

        var result = await _conversions.ConvertAsync(id, HttpContext.RequestAborted);

        if (result.IsConverted)
        {
            await _notifier.SuccessAsync(H["The signed proposal was converted."]);
        }
        else if (!string.IsNullOrEmpty(result.Error))
        {
            await _notifier.ErrorAsync(H["{0}", result.Error]);
        }
        else
        {
            await _notifier.InformationAsync(H["The client hasn't signed everything yet."]);
        }

        return ShowEstimate("Detail", id);
    }

    /// <summary>
    /// Closes a signed proposal without an agreement.
    /// </summary>
    [HttpPost]
    [Admin("proposals/close/{id}", "ProposalsClose")]
    public async Task<IActionResult> Close(string id, string reason)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates) ||
            !await _authorizationService.AuthorizeAsync(User, AgreementsPermissions.ManageAgreements))
        {
            return Forbid();
        }

        var result = await _conversions.CloseAsync(id, reason, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted);

        if (!string.IsNullOrEmpty(result.Error))
        {
            await _notifier.ErrorAsync(H["{0}", result.Error]);
        }
        else if (result.Conversion.ClientToldUtc is not null)
        {
            await _notifier.SuccessAsync(H["The proposal was closed without an agreement, and the client was told by e-mail."]);
        }
        else
        {
            await _notifier.WarningAsync(H["The proposal was closed without an agreement. The client wasn't told by e-mail yet: look at the proposal's card for how that goes on."]);
        }

        return ShowEstimate("Detail", id);
    }

    /// <summary>
    /// Makes the renewal proposal of an agreement, or opens the one there is.
    /// </summary>
    [HttpPost]
    [Admin("proposals/renew/{agreementId}", "ProposalsRenew")]
    public async Task<IActionResult> Renew(string agreementId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates) ||
            !await _authorizationService.AuthorizeAsync(User, AgreementsPermissions.RenewAgreements))
        {
            return Forbid();
        }

        var result = await _renewals.CreateAsync(agreementId, isMadeByPolicy: false, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            await _notifier.ErrorAsync(H["{0}", string.Join(" ", result.Errors)]);

            return RedirectToAction("Edit", "Agreements", new { area = AgreementsConstants.Features.Agreements, id = agreementId });
        }

        if (!result.AlreadyDone)
        {
            await _notifier.SuccessAsync(H["The renewal proposal was drafted. Check it, then send it."]);
        }

        return ShowEstimate("Detail", result.Estimate.ItemId);
    }

    private RedirectToActionResult ShowEstimate(string action, string id)
        => RedirectToAction(action, "EstimatesAdmin", new { area = InvoicingConstants.Features.Area, itemId = id });
}
