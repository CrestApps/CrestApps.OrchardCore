using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Proposals.Services;
using CrestApps.OrchardCore.Proposals.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Proposals.Drivers;

/// <summary>
/// Makes and opens the renewal proposal of an agreement from its editor.
/// </summary>
internal sealed class AgreementRenewalProposalDisplayDriver : DisplayDriver<Agreement>
{
    private static readonly LocalizationSource _renewalSource = LocalizationSource.Create<AgreementRenewalProposalDisplayDriver>("Renewal proposal");

    private readonly ISession _session;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AgreementRenewalProposalDisplayDriver(
        ISession session,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor)
    {
        _session = session;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    public override async Task<IDisplayResult> EditAsync(Agreement agreement, BuildEditorContext context)
    {
        // Only one that ends, and that nothing renewed yet, can be renewed.
        if (context.IsNew || agreement.EndDate is null || !string.IsNullOrEmpty(agreement.RenewedById) || agreement.Status is not (AgreementStatus.Active or AgreementStatus.Expired))
        {
            return null;
        }

        var user = _httpContextAccessor.HttpContext?.User;

        if (user is null || !await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ViewEstimates))
        {
            return null;
        }

        return Initialize<AgreementRenewalProposalViewModel>("AgreementRenewalProposal_Edit", async model =>
        {
            var open = await ProposalRenewalService.FindOpenAsync(_session, agreement.ItemId);

            model.AgreementId = agreement.ItemId;
            model.RenewsByProposal = agreement.RenewalPolicy?.ByProposal == true;
            model.EstimateId = open?.ItemId;
            model.EstimateNumber = open?.Number;
            model.CanCreate = await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ManageEstimates)
                && await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.RenewAgreements);
        }).Location(l => l.Zone("Content", "8").Card(_renewalSource, "65"));
    }
}
