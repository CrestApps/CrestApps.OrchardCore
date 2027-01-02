using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// A priced offer sent to a customer before the work: the same header and lines as an invoice, numbered when it is sent,
/// accepted or declined by the customer, and turned into an invoice.
/// </summary>
public sealed class Estimate : InvoicingDocument
{
    /// <summary>
    /// Gets or sets where the estimate stands.
    /// </summary>
    public EstimateStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the last day the offer can be accepted, a date in the site's time zone.
    /// </summary>
    public DateOnly? ExpiryDate { get; set; }

    /// <summary>
    /// Gets or sets the percent of the total asked as a deposit, such as 30.
    /// </summary>
    public decimal? DepositPercent { get; set; }

    /// <summary>
    /// Gets or sets the amount asked as a deposit, used instead of <see cref="DepositPercent"/> when set.
    /// </summary>
    public decimal? DepositAmount { get; set; }

    /// <summary>
    /// Gets or sets what accepting the estimate invoices at once.
    /// </summary>
    public EstimateConversion OnAcceptance { get; set; }

    /// <summary>
    /// Gets or sets who accepted the offer, when, from where, and the terms they were shown, as an estimate accepted
    /// before acceptances were kept as <see cref="AcceptanceEvidence"/> keeps it. New acceptances leave it empty; read
    /// both through <see cref="EstimateAcceptanceExtensions.GetAcceptanceEvidence"/>.
    /// </summary>
    public EstimateAcceptance Acceptance { get; set; }

    /// <summary>
    /// Gets or sets the evidence of the acceptance, kept the way every signature and assent is (Signatures): who, when,
    /// how, what the estimate said with its SHA-256, the statement they were shown, if any, the browser and the network
    /// address.
    /// </summary>
    public AssentEvidence AcceptanceEvidence { get; set; }

    /// <summary>
    /// Gets or sets why the customer declined, when they said.
    /// </summary>
    public string DeclineReason { get; set; }

    /// <summary>
    /// Gets or sets when it was sent, in UTC.
    /// </summary>
    public DateTime? SentUtc { get; set; }

    /// <summary>
    /// Gets or sets when the customer accepted or declined it, or it expired, in UTC.
    /// </summary>
    public DateTime? ClosedUtc { get; set; }

    /// <summary>
    /// Gets or sets the revision, from 1. A revision of a sent estimate is numbered after it, such as <c>EST-1001-2</c>.
    /// </summary>
    public int Revision { get; set; } = 1;

    /// <summary>
    /// Gets or sets the number the revisions of an estimate share, such as <c>EST-1001</c>.
    /// </summary>
    public string BaseNumber { get; set; }

    /// <summary>
    /// Gets or sets the estimate this one revises.
    /// </summary>
    public string RevisionOfId { get; set; }

    /// <summary>
    /// Gets or sets the revision that replaced this estimate.
    /// </summary>
    public string ReplacedById { get; set; }

    /// <summary>
    /// Gets the invoices made from the estimate: a deposit invoice, then the invoice of the work.
    /// </summary>
    public IList<string> InvoiceIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the totals of the recurring lines in the offer, one per frequency. <see cref="InvoicingDocument.Totals"/>
    /// holds the one-time totals. Computed.
    /// </summary>
    public IList<EstimateRecurringTotal> RecurringTotals { get; set; } = [];

    /// <summary>
    /// Gets or sets what the recurring lines in the offer come to each month (a quarterly total divided by three, a
    /// yearly one by twelve), rounded to the currency. Computed.
    /// </summary>
    public decimal MonthlyRecurringTotal { get; set; }

    /// <summary>
    /// Gets or sets the approval of the estimate's margin or discount, when it crossed a threshold of
    /// <see cref="EstimateApprovalSettings"/>.
    /// </summary>
    public EstimateMarginApproval MarginApproval { get; set; }

    /// <summary>
    /// Gets or sets what the sections of the accepted estimate were turned into, such as an order or a project: one
    /// record per section, made once.
    /// </summary>
    public IList<EstimateConversionRecord> Conversions { get; set; } = [];

    /// <summary>
    /// Gets or sets the content item id of the sales opportunity the estimate quotes, when it quotes one.
    /// </summary>
    public string OpportunityId { get; set; }

    /// <summary>
    /// The e-mail address the estimate is sent to, when it isn't that of <see cref="InvoicingDocument.BillTo"/>, such as
    /// that of the person who signs it.
    /// </summary>
    public string RecipientEmail { get; set; }

    /// <summary>
    /// Gets or sets whether only a signature accepts the estimate. The module that collects the signature sets it, and
    /// accepts with <see cref="EstimateAcceptanceRequest.Evidence"/>; until then the estimate can't be marked accepted or
    /// invoiced.
    /// </summary>
    public bool RequiresSignature { get; set; }

    /// <summary>
    /// Gets or sets the paid prepayments the offer promises to deduct from the invoice made when it is accepted. Set when
    /// the estimate is sent.
    /// </summary>
    public IList<EstimatePrepaymentCredit> PrepaymentCredits { get; set; } = [];
}

/// <summary>
/// Where an estimate stands.
/// </summary>
public enum EstimateStatus
{
    /// <summary>
    /// Being written; no number yet.
    /// </summary>
    Draft = 0,

    /// <summary>
    /// Numbered and sent; waiting for the customer.
    /// </summary>
    Sent = 1,

    /// <summary>
    /// The customer accepted it.
    /// </summary>
    Accepted = 2,

    /// <summary>
    /// The customer declined it.
    /// </summary>
    Declined = 3,

    /// <summary>
    /// Its expiry date passed before the customer answered.
    /// </summary>
    Expired = 4,

    /// <summary>
    /// Withdrawn, or replaced by a revision.
    /// </summary>
    Canceled = 5,

    /// <summary>
    /// Turned into the invoice of the work.
    /// </summary>
    Invoiced = 6,

    /// <summary>
    /// A draft whose margin or discount crossed a threshold, waiting for approval before it is sent. Approved or
    /// rejected, it is a draft again.
    /// </summary>
    PendingApproval = 7,
}

/// <summary>
/// What turning an estimate into an invoice bills.
/// </summary>
public enum EstimateConversion
{
    /// <summary>
    /// Nothing: staff invoice it later.
    /// </summary>
    None = 0,

    /// <summary>
    /// The whole estimate, as the invoice of the work.
    /// </summary>
    Full = 1,

    /// <summary>
    /// The deposit only, as a prepayment invoice.
    /// </summary>
    Deposit = 2,
}

/// <summary>
/// What a section of an accepted estimate was turned into by a conversion target, or why it could not be.
/// </summary>
public sealed class EstimateConversionRecord
{
    /// <summary>
    /// Gets or sets the section's id (<see cref="EstimateSection.Id"/>); one record per section.
    /// </summary>
    public string SectionId { get; set; }

    /// <summary>
    /// Gets or sets the name of the conversion target, such as <c>Agreement</c>.
    /// </summary>
    public string Target { get; set; }

    /// <summary>
    /// Gets or sets the record made, as <c>Kind:Id</c>, once it is made.
    /// </summary>
    public string TargetRef { get; set; }

    /// <summary>
    /// Gets or sets where the conversion stands.
    /// </summary>
    public EstimateConversionStatus Status { get; set; }

    /// <summary>
    /// Gets or sets why the last attempt made nothing.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets how many times it was tried.
    /// </summary>
    public int Attempts { get; set; }

    /// <summary>
    /// Gets or sets when the record was made, or the last attempt failed, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// Where the conversion of a section stands.
/// </summary>
public enum EstimateConversionStatus
{
    /// <summary>
    /// The record was made.
    /// </summary>
    Done = 0,

    /// <summary>
    /// The target made nothing; it can be tried again.
    /// </summary>
    Failed = 1,
}

/// <summary>
/// The record of a customer accepting an estimate.
/// </summary>
public sealed class EstimateAcceptance
{
    /// <summary>
    /// Gets or sets the name the customer typed.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets when they accepted, in UTC.
    /// </summary>
    public DateTime AcceptedUtc { get; set; }

    /// <summary>
    /// Gets or sets the address they accepted from.
    /// </summary>
    public string IpAddress { get; set; }

    /// <summary>
    /// Gets or sets the terms printed on the estimate they accepted.
    /// </summary>
    public string TermsShown { get; set; }

    /// <summary>
    /// Gets or sets the user who accepted, when they were signed in.
    /// </summary>
    public string UserId { get; set; }
}
