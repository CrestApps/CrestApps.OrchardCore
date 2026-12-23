using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Proposals.Indexes;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Exports and erases the person who signs a proposal. A proposal that isn't signed yet can't be signed any more after that:
/// what they would sign no longer says what was sent. The signature requests themselves are Signatures' own.
/// </summary>
internal sealed class ProposalPersonalDataContributor : IPersonalDataContributor
{
    /// <summary>
    /// The kind of an exported or erased proposal.
    /// </summary>
    public const string RecordKind = "Proposal";

    private const int BatchSize = 100;

    private readonly ISession _session;
    private readonly IEstimateStore _estimates;
    private readonly AgreementPersonalDataEraser _agreements;
    private readonly ISignatureRequestService _requests;
    private readonly IClock _clock;
    internal readonly IStringLocalizer S;

    public ProposalPersonalDataContributor(
        ISession session,
        IEstimateStore estimates,
        AgreementPersonalDataEraser agreements,
        ISignatureRequestService requests,
        IClock clock,
        IStringLocalizer<ProposalPersonalDataContributor> stringLocalizer)
    {
        _session = session;
        _estimates = estimates;
        _agreements = agreements;
        _requests = requests;
        _clock = clock;
        S = stringLocalizer;
    }

    public async Task IdentifyAsync(PersonalDataSubject subject, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subject);

        foreach (var estimate in await FindAsync(subject, cancellationToken))
        {
            var (name, email) = SignerOf(estimate);

            subject.AddName(name);
            subject.AddEmail(email);
        }
    }

    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var estimate in await FindAsync(context.Subject, cancellationToken))
        {
            var (name, email) = SignerOf(estimate);
            var record = context.Add(RecordKind, estimate.ItemId, estimate.Number, estimate.CreatedUtc);

            record.Fields["Status"] = estimate.Status.ToString();
            record.Fields["SignerName"] = name;
            record.Fields["SignerEmail"] = email;
            record.Fields["Agreed"] = estimate.GetProposalOffer()?.Summary is { } summary ? string.Join('\n', summary) : null;
        }
    }

    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var kept = false;

        foreach (var estimate in await FindAsync(context.Subject, cancellationToken))
        {
            // Also one whose conversion isn't finished, or not even begun as after a crash: it still checks what was signed.
            var isSigned = estimate.HasAcceptance()
                || estimate.GetProposalConversion() is not null
                || await ProposalSignatures.FindSignedAsync(estimate, _requests, cancellationToken) is not null;

            if (estimate.GetProposalTerms() is { } terms)
            {
                terms.SignerName = context.ReplaceName(terms.SignerName);
                terms.SignerEmail = null;
                terms.SignerParty = default;
                estimate.Put(terms);
            }

            if (estimate.GetProposalOffer() is { } offer)
            {
                offer.Signer.Name = context.ReplaceName(offer.Signer.Name);
                offer.Signer.Email = null;
                offer.Signer.Party = default;
                offer.TermsTemplate = context.Scrub(offer.TermsTemplate);

                if (isSigned)
                {
                    // What was agreed is kept, as the signed copy is. The person goes out of the agreement it holds, which it
                    // may still become. Its terms stay as they were signed, and so does the fingerprint.
                    kept = true;
                    offer.Summary = [.. (offer.Summary ?? []).Select(context.Scrub)];

                    if (!string.IsNullOrEmpty(offer.AgreementJson))
                    {
                        var agreement = ProposalAgreements.ReadFrozen(offer);

                        _agreements.Erase(agreement, context);
                        offer.AgreementJson = ProposalFingerprint.KeepTerms(offer, ProposalAgreements.Write(agreement));
                        offer.AgreementErasedUtc = _clock.UtcNow;
                    }
                }
                else
                {
                    offer.DocumentHtml = null;
                    offer.Fingerprint = null;
                    offer.AgreementJson = null;
                    offer.AgreementSha256 = null;
                    offer.Summary = [];
                    estimate.Terms = context.Scrub(estimate.Terms);
                }

                estimate.Put(offer);
            }

            if (estimate.GetProposalConversion() is { ClosedReason: not null } conversion)
            {
                conversion.ClosedReason = context.Scrub(conversion.ClosedReason);
                estimate.Put(conversion);
            }

            estimate.RecipientEmail = null;
            await _estimates.UpdateAsync(estimate, cancellationToken);
            context.Result.Count(RecordKind);
        }

        if (kept)
        {
            context.Result.Warnings.Add(S["The terms of the proposals the person signed were kept: they prove what was agreed."].Value);
        }
    }

    private static (string Name, string Email) SignerOf(Estimate estimate)
        => estimate.GetProposalOffer()?.Signer is { } signer
            ? (signer.Name, signer.Email)
            : (estimate.GetProposalTerms()?.SignerName, estimate.GetProposalTerms()?.SignerEmail);

    private async Task<IReadOnlyList<Estimate>> FindAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, Estimate>(StringComparer.Ordinal);

        foreach (var emails in subject.Emails.Select(email => email.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).Chunk(BatchSize))
        {
            Keep(await _session.Query<Estimate, ProposalIndex>(index => index.SignerEmail.IsIn(emails), collection: InvoicingConstants.CollectionName).ListAsync(cancellationToken));
        }

        // A contact is found by who they are too: the proposal may have gone to another address than the request names.
        foreach (var parties in subject.Parties.Where(party => !party.IsEmpty).Select(party => party.ToString()).Distinct(StringComparer.Ordinal).Chunk(BatchSize))
        {
            Keep(await _session.Query<Estimate, ProposalIndex>(index => index.SignerParty.IsIn(parties), collection: InvoicingConstants.CollectionName).ListAsync(cancellationToken));
        }

        return [.. found.Values.OrderBy(estimate => estimate.CreatedUtc)];

        void Keep(IEnumerable<Estimate> estimates)
        {
            foreach (var estimate in estimates)
            {
                found.TryAdd(estimate.ItemId, estimate);
            }
        }
    }
}
