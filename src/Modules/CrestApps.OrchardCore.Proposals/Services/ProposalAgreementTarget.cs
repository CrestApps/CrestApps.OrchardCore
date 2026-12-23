using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Makes the agreement the client signed. It is made from the frozen offer alone, never from the section, and only by the
/// conversion of a signed proposal, so nobody can choose it.
/// </summary>
internal sealed class ProposalAgreementTarget : IEstimateConversionTarget
{
    public const string TargetName = "Agreement";

    private readonly IAgreementManager _agreements;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private string _refusal;
    internal readonly IStringLocalizer S;

    public ProposalAgreementTarget(
        IAgreementManager agreements,
        ISiteService siteService,
        IClock clock,
        IStringLocalizer<ProposalAgreementTarget> stringLocalizer)
    {
        _agreements = agreements;
        _siteService = siteService;
        _clock = clock;
        S = stringLocalizer;
    }

    public string Name => TargetName;

    public bool CanBeChosen => false;

    public bool CanConvert(Estimate estimate, EstimateSection section)
        => estimate.GetProposalOffer() is { AgreementJson: not null } offer
            && string.Equals(offer.SectionId, section.Id, StringComparison.Ordinal)
            && ProposalFingerprint.Matches(estimate, offer)
            && estimate.AcceptanceEvidence is not null;

    public string ExplainRefusal(Estimate estimate, EstimateSection section)
        => _refusal ?? (CanConvert(estimate, section) ? null : S["Only a signed proposal becomes an agreement, exactly as it was signed."]);

    public async Task<string> ConvertAsync(Estimate estimate, EstimateSection section, CancellationToken cancellationToken = default)
    {
        var offer = estimate.GetProposalOffer();

        // Made before a crash, or by the renewal itself: its ID was decided when the proposal was sent.
        if (await _agreements.FindByIdAsync(offer.AgreementId, cancellationToken) is { } made)
        {
            return RefOf(made.ItemId);
        }

        var signedUtc = estimate.AcceptanceEvidence.SignedUtc;
        var agreement = ProposalAgreements.Read(offer, await ProposalDays.OfAsync(_siteService, _clock, signedUtc), signedUtc);
        var validation = await _agreements.ValidateAsync(agreement, cancellationToken);

        if (!validation.Succeeded)
        {
            _refusal = string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));

            return null;
        }

        await _agreements.CreateAsync(agreement, cancellationToken);

        return RefOf(agreement.ItemId);
    }

    /// <summary>
    /// The agreement as the estimate keeps it.
    /// </summary>
    public static string RefOf(string agreementId)
        => new RecordRef(AgreementsConstants.RecordKind, agreementId).ToString();
}
