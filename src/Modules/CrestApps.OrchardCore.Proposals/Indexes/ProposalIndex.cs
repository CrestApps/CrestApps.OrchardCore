using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Proposals.Indexes;

/// <summary>
/// What has to be found of the estimates that are proposals.
/// </summary>
public sealed class ProposalIndex : MapIndex
{
    /// <summary>
    /// The estimate.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Whether it can still be signed: a draft, one waiting for approval or a sent one.
    /// </summary>
    public bool IsOpen { get; set; }

    /// <summary>
    /// When to convert it, or <see langword="null"/> when there is nothing to do.
    /// </summary>
    public DateTime? NextAttemptUtc { get; set; }

    /// <summary>
    /// The agreement it became.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// The agreement it renews.
    /// </summary>
    public string RenewsAgreementId { get; set; }

    /// <summary>
    /// The request of the master agreement that waits with it.
    /// </summary>
    public string WaiverRequestId { get; set; }

    /// <summary>
    /// The signer's e-mail address, in lower case.
    /// </summary>
    public string SignerEmail { get; set; }

    /// <summary>
    /// The party that signs, such as <c>Contact:4x…</c>.
    /// </summary>
    public string SignerParty { get; set; }
}

/// <summary>
/// Indexes the estimates that are proposals.
/// </summary>
public sealed class ProposalIndexProvider : IndexProvider<Estimate>
{
    internal const int IdLength = 26;
    internal const int EmailLength = 254;
    internal const int PartyLength = 200;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProposalIndexProvider"/> class.
    /// </summary>
    public ProposalIndexProvider()
    {
        CollectionName = InvoicingConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<Estimate> context)
    {
        context
            .For<ProposalIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .When(estimate => estimate.GetProposalTerms() is not null)
            .Map(estimate =>
            {
                var terms = estimate.GetProposalTerms();
                var signer = estimate.GetProposalOffer()?.Signer;
                var party = signer?.Party ?? terms.SignerParty;
                var conversion = estimate.GetProposalConversion();

                return new ProposalIndex
                {
                    ItemId = estimate.ItemId,
                    IsOpen = estimate.Status is EstimateStatus.Draft or EstimateStatus.PendingApproval or EstimateStatus.Sent,
                    NextAttemptUtc = conversion is null || conversion.IsDone() ? null : conversion.NextAttemptUtc,
                    AgreementId = Truncate(conversion?.AgreementId, IdLength),
                    RenewsAgreementId = Truncate(terms.RenewsAgreementId, IdLength),
                    WaiverRequestId = Truncate(estimate.GetProposalSigning()?.WaiverRequestId, IdLength),
                    SignerEmail = Truncate((signer?.Email ?? terms.SignerEmail)?.Trim().ToLowerInvariant(), EmailLength),
                    SignerParty = party.IsEmpty ? null : Truncate(party.ToString(), PartyLength),
                };
            });
    }

    private static string Truncate(string value, int length)
        => string.IsNullOrEmpty(value) ? null : value.Length <= length ? value : value[..length];
}
