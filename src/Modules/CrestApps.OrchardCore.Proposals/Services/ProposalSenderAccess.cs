using System.Security.Claims;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Proposals.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Whether whoever sends a proposal may agree to what it says. Checked when it is sent, for the one who sends it: signing it
/// makes an agreement and its billing without asking anyone else.
/// </summary>
internal sealed class ProposalSenderAccess
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAgreementBillingService _billing;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    internal readonly IStringLocalizer S;

    public ProposalSenderAccess(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IAgreementBillingService billing,
        ISiteService siteService,
        IClock clock,
        IStringLocalizer<ProposalSenderAccess> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _billing = billing;
        _siteService = siteService;
        _clock = clock;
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
    /// <param name="startDate">The day the agreement starts, or <see langword="null"/> for the day the client signs.</param>
    public async Task<List<string>> CheckAsync(ProposalTerms terms, bool makesAgreement, AgreementCollectionMode collectionMode, AgreementCollectionMode usualMode, DateOnly? startDate)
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
            else if (makesAgreement && await ChargesThePastAsync(collectionMode, startDate))
            {
                errors.Add(S["The renewal starts before today and is charged automatically, so the days before today are charged as soon as the client signs. Only someone who may issue invoices can send it."]);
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

        if (makesAgreement && await ChargesThePastAsync(collectionMode, startDate) && !await CanIssueInvoicesAsync(user))
        {
            errors.Add(PastStart);
        }

        return errors;
    }

    /// <summary>
    /// What someone is told who may not have days that are over charged.
    /// </summary>
    public string PastStart
        => S["The agreement starts before today and is charged automatically, so the days before today are charged as soon as the client signs. You need permission to issue invoices for that. Choose today or a later day, or ask someone who can to send it."];

    /// <summary>
    /// Whether the agreement charges days that are over already. A day that is still to come when the proposal is sent, and
    /// over when the client signs, is what they agreed to and isn't asked about again.
    /// </summary>
    public async Task<bool> ChargesThePastAsync(AgreementCollectionMode collectionMode, DateOnly? startDate)
        => collectionMode == AgreementCollectionMode.AutoPay
            && startDate is { } start
            && start < await SiteDates.GetTodayAsync(_siteService, _clock);

    /// <summary>
    /// How the agreement of a proposal is collected, and how it is when nobody chooses.
    /// </summary>
    public async Task<(AgreementCollectionMode Mode, AgreementCollectionMode Usual)> GetCollectionModeAsync(ProposalTerms terms, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(terms);

        // A renewal goes on being collected as the agreement it renews, whatever the site's default is by now.
        var usual = !string.IsNullOrEmpty(terms.RenewsAgreementId)
            ? (await _billing.FindAsync(terms.RenewsAgreementId, cancellationToken))?.CollectionMode ?? AgreementCollectionMode.Manual
            : (await _siteService.GetSettingsAsync<AgreementBillingSettings>()).DefaultCollectionMode;

        return (terms.CollectionMode ?? usual, usual);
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
