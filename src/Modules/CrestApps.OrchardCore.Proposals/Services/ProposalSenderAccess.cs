using System.Security.Claims;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Proposals.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Whether whoever sends a proposal may agree to what it says. Checked when it is sent, for the one who sends it: signing it
/// makes an agreement and its billing without asking anyone else.
/// </summary>
internal sealed class ProposalSenderAccess
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    internal readonly IStringLocalizer S;

    public ProposalSenderAccess(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<ProposalSenderAccess> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <summary>
    /// The ID of the user who sends, or <see langword="null"/> when the site does.
    /// </summary>
    public string UserId
        => User?.FindFirstValue(ClaimTypes.NameIdentifier);

    private ClaimsPrincipal User
        => _httpContextAccessor.HttpContext?.User is { Identity.IsAuthenticated: true } user ? user : null;

    /// <summary>
    /// Says what the sender isn't allowed to agree to.
    /// </summary>
    /// <param name="terms">The terms of the proposal.</param>
    /// <param name="makesAgreement">Whether signing it makes an agreement.</param>
    /// <param name="collectionMode">How the agreement is collected.</param>
    /// <param name="usualMode">How it is collected when nobody chooses: the site's default, or as the agreement it renews.</param>
    public async Task<List<string>> CheckAsync(ProposalTerms terms, bool makesAgreement, AgreementCollectionMode collectionMode, AgreementCollectionMode usualMode)
    {
        ArgumentNullException.ThrowIfNull(terms);

        var errors = new List<string>();

        if (User is not { } user)
        {
            // Nobody is signed in, as in a background task. Only a renewal exactly as the agreement itself says goes out then.
            if (!terms.IsMadeByPolicy || string.IsNullOrEmpty(terms.RenewsAgreementId) || terms.IssueFirstInvoice || collectionMode != usualMode)
            {
                errors.Add(S["Only a person can send this proposal."]);
            }

            return errors;
        }

        if (!await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ManageEstimates))
        {
            errors.Add(S["You can't send proposals."]);
        }

        if (makesAgreement && !await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.ManageAgreements))
        {
            errors.Add(S["Signing this proposal makes an agreement, and you can't manage agreements. Ask someone who can to send it."]);
        }

        if (!string.IsNullOrEmpty(terms.RenewsAgreementId) && !await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.RenewAgreements))
        {
            errors.Add(S["Signing this proposal renews an agreement, and you can't renew agreements. Ask someone who can to send it."]);
        }

        if ((terms.IssueFirstInvoice || makesAgreement && collectionMode != usualMode) && !await CanIssueInvoicesAsync(user))
        {
            errors.Add(S["This proposal issues an invoice or changes how the client is charged, and you can't issue invoices. Ask someone who can to send it."]);
        }

        return errors;
    }

    /// <summary>
    /// Whether the signed-in user may write the terms of an agreement in a proposal.
    /// </summary>
    public async Task<bool> CanWriteTermsAsync()
        => User is { } user && await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.ManageAgreements);

    /// <summary>
    /// Whether the signed-in user may choose how a client is charged, and that an invoice is issued.
    /// </summary>
    public async Task<bool> CanIssueInvoicesAsync()
        => User is { } user && await CanIssueInvoicesAsync(user);

    private Task<bool> CanIssueInvoicesAsync(ClaimsPrincipal user)
        => _authorizationService.AuthorizeAsync(user, InvoicingPermissions.IssueInvoices);
}
