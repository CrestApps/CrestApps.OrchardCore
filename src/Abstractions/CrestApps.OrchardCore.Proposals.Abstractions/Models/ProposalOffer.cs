namespace CrestApps.OrchardCore.Proposals.Models;

/// <summary>
/// The offer a client signs, frozen on the estimate when the proposal is sent. The agreement and the first invoice are made
/// from it alone: a later change of the agreement type, the terms template or the settings changes nothing.
/// </summary>
public sealed class ProposalOffer
{
    /// <summary>
    /// When the offer was frozen.
    /// </summary>
    public DateTime FrozenUtc { get; set; }

    /// <summary>
    /// The ID of the user who sent it. Empty when the site sent it by itself.
    /// </summary>
    public string SentByUserId { get; set; }

    /// <summary>
    /// The person who signs it.
    /// </summary>
    public ProposalSigner Signer { get; set; } = new();

    /// <summary>
    /// The section of the estimate that becomes the agreement. Empty when the proposal makes no agreement.
    /// </summary>
    public string SectionId { get; set; }

    /// <summary>
    /// The ID the agreement gets, chosen now so that it can only be made once.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// The whole agreement as JSON, as text so that not one character of it changes. Its days are worked out from
    /// <see cref="StartDate"/>, <see cref="EndDate"/> and <see cref="TermMonths"/>.
    /// </summary>
    public string AgreementJson { get; set; }

    /// <summary>
    /// The SHA-256 of <see cref="AgreementJson"/> as it was frozen, which the fingerprint holds.
    /// </summary>
    public string AgreementSha256 { get; set; }

    /// <summary>
    /// Where the parts that modules keep on the agreement hold personal data, as JSON pointers into its properties. Worked out
    /// when the offer is frozen, and held by the fingerprint: only these can be erased later.
    /// </summary>
    public IList<string> AgreementPersonalPaths { get; set; }

    /// <summary>
    /// When a person was erased from <see cref="AgreementJson"/>. What was agreed is still that of the fingerprint: only the
    /// names of the agreement and its lines, its notes and <see cref="AgreementPersonalPaths"/> may differ since.
    /// </summary>
    public DateTime? AgreementErasedUtc { get; set; }

    /// <summary>
    /// The first day of the agreement. Empty means the day the client signs.
    /// </summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>
    /// The last day of the agreement, when it is known already.
    /// </summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>
    /// How many months the agreement runs. Empty, with no <see cref="EndDate"/>, means until it is canceled.
    /// </summary>
    public int? TermMonths { get; set; }

    /// <summary>
    /// How many months each recurring line runs, for the lines that end before the agreement, by the ID of the agreement's
    /// line.
    /// </summary>
    public Dictionary<string, int> LineMonths { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// What each recurring line comes to, as the billing of the agreement worked it out and the text says it.
    /// </summary>
    public IList<ProposalCharge> Charges { get; set; } = [];

    /// <summary>
    /// The agreement this proposal renews.
    /// </summary>
    public string RenewsAgreementId { get; set; }

    /// <summary>
    /// The waiver document the client must have signed as well, such as a master service agreement.
    /// </summary>
    public string WaiverDocumentId { get; set; }

    /// <summary>
    /// Whether the first invoice is issued once the proposal is signed.
    /// </summary>
    public bool IssueFirstInvoice { get; set; }

    /// <summary>
    /// What the first invoice comes to, less the prepayments. Empty when there is no first invoice.
    /// </summary>
    public decimal? FirstInvoiceTotal { get; set; }

    /// <summary>
    /// The terms before their merge fields were filled in, for a revision.
    /// </summary>
    public string TermsTemplate { get; set; }

    /// <summary>
    /// The terms of the agreement in words, a line each, as they are printed.
    /// </summary>
    public IList<string> Summary { get; set; } = [];

    /// <summary>
    /// The document the client signs, as HTML.
    /// </summary>
    public string DocumentHtml { get; set; }

    /// <summary>
    /// The SHA-256 of every value of the offer, which is printed in the document. It ties the signature to these values.
    /// </summary>
    public string Fingerprint { get; set; }
}
