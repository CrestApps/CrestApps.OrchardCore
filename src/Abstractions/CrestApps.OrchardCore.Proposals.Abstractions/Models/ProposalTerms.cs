using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Proposals.Models;

/// <summary>
/// What staff choose on an estimate that a client signs, kept on the estimate. An empty value is the agreement type's own.
/// Nothing reads it once the proposal is sent: the <see cref="ProposalOffer"/> made from it then is what counts.
/// </summary>
public sealed class ProposalTerms
{
    /// <summary>
    /// Whether the client signs the estimate online, which makes it a proposal.
    /// </summary>
    public bool RequiresSignature { get; set; }

    /// <summary>
    /// The agreement type the agreement starts from. Empty for a plain recurring service.
    /// </summary>
    public string AgreementTypeId { get; set; }

    /// <summary>
    /// The name of the agreement. Empty means the type's name, or the estimate's reference.
    /// </summary>
    public string AgreementName { get; set; }

    /// <summary>
    /// The first day of the agreement. Empty means the day the client signs.
    /// </summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>
    /// How many months the agreement runs.
    /// </summary>
    public int? TermMonths { get; set; }

    /// <summary>
    /// Whether the agreement runs until it is canceled, whatever the term of its type.
    /// </summary>
    public bool RunsUntilCanceled { get; set; }

    /// <summary>
    /// The hours included in each <see cref="IncludedHoursPeriod"/>.
    /// </summary>
    public decimal? IncludedHours { get; set; }

    /// <summary>
    /// How often the included hours start again.
    /// </summary>
    public EntitlementPeriod IncludedHoursPeriod { get; set; } = EntitlementPeriod.Month;

    /// <summary>
    /// The price of an hour past the included ones.
    /// </summary>
    public decimal? OverageRate { get; set; }

    /// <summary>
    /// What happens when the term ends. Empty means what the type says.
    /// </summary>
    public ProposalRenewal? Renewal { get; set; }

    /// <summary>
    /// How much the prices go up at a renewal, in percent.
    /// </summary>
    public decimal? RenewalUpliftPercent { get; set; }

    /// <summary>
    /// How many months a renewal runs. Empty means as long as the term before it.
    /// </summary>
    public int? RenewalTermMonths { get; set; }

    /// <summary>
    /// How the agreement is collected. Empty means the site's default when the proposal is sent.
    /// </summary>
    public AgreementCollectionMode? CollectionMode { get; set; }

    /// <summary>
    /// Whether the client's paid prepayments, such as for an audit, are deducted from the first invoice.
    /// </summary>
    public bool DeductPrepayments { get; set; } = true;

    /// <summary>
    /// Whether the first invoice is issued once the proposal is signed, rather than left as a draft.
    /// </summary>
    public bool IssueFirstInvoice { get; set; }

    /// <summary>
    /// The person who signs. Empty means the estimate's contact.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// The e-mail address of the person who signs. Empty means that of <see cref="SignerParty"/>, or the estimate's contact.
    /// </summary>
    public string SignerEmail { get; set; }

    /// <summary>
    /// The person who signs as a record, such as a contact of the account, so that what they signed is found by it.
    /// </summary>
    public PartyRef SignerParty { get; set; }

    /// <summary>
    /// The agreement this proposal renews.
    /// </summary>
    public string RenewsAgreementId { get; set; }

    /// <summary>
    /// Whether the site made this renewal proposal because the agreement says so, and nobody changed it since. Only such a
    /// proposal is sent without a person.
    /// </summary>
    public bool IsMadeByPolicy { get; set; }
}
