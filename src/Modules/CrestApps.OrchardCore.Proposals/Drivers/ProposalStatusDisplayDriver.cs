using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Proposals.Services;
using CrestApps.OrchardCore.Proposals.ViewModels;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Proposals.Drivers;

/// <summary>
/// Shows on the page of an estimate where its proposal stands and what it became.
/// </summary>
internal sealed class ProposalStatusDisplayDriver : DisplayDriver<Estimate>
{
    private readonly IAgreementManager _agreements;
    private readonly IInvoiceManager _invoices;
    private readonly ICatalog<WaiverDocument> _waivers;
    private readonly ISignatureRequestService _requests;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public ProposalStatusDisplayDriver(
        IAgreementManager agreements,
        IInvoiceManager invoices,
        ICatalog<WaiverDocument> waivers,
        ISignatureRequestService requests,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor)
    {
        _agreements = agreements;
        _invoices = invoices;
        _waivers = waivers;
        _requests = requests;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    public override IDisplayResult Display(Estimate estimate, BuildDisplayContext context)
    {
        if (estimate.GetProposalOffer() is not { } offer)
        {
            return null;
        }

        return Initialize<ProposalStatusViewModel>("ProposalStatus_DetailAdmin", async model =>
        {
            var user = _httpContextAccessor.HttpContext?.User;

            model.Estimate = estimate;
            model.Offer = offer;
            model.Conversion = estimate.GetProposalConversion();
            model.IsSigned = model.Conversion is not null || await ProposalSignatures.FindSignedAsync(estimate, _requests, CancellationToken.None) is not null;
            model.WaiverName = string.IsNullOrEmpty(offer.WaiverDocumentId) ? null : (await _waivers.FindByIdAsync(offer.WaiverDocumentId))?.Name;
            model.CanConvert = await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ManageEstimates);

            // A renewal is saved before the proposal says so, so its agreement is looked for as well.
            model.CanClose = model.CanConvert
                && model.IsSigned
                && await ProposalConversionService.CanCloseAsync(estimate, _invoices, CancellationToken.None)
                && await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.ManageAgreements)
                && (string.IsNullOrEmpty(offer.AgreementId) || await _agreements.FindByIdAsync(offer.AgreementId) is null);

            if (model.Conversion?.AgreementId is { } agreementId
                && await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.ManageAgreements)
                && await _agreements.FindByIdAsync(agreementId) is { } agreement)
            {
                model.AgreementName = $"{agreement.Number} - {agreement.Name}";
            }

            if (model.Conversion?.InvoiceId is { } invoiceId)
            {
                model.InvoiceNumber = (await _invoices.FindByIdAsync(invoiceId))?.Number;
            }
        }).Location(OrchardCoreConstants.DisplayType.DetailAdmin, "Sidebar:5");
    }
}
