using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// What was billed of one agreement; its id is the agreement's. Every charge is written here in the same transaction as
/// the invoice that asks for it, under a key that never changes, so nothing is billed twice or forgotten, whoever bills
/// it and however often.
/// </summary>
public sealed class AgreementBillingRecord : CatalogItem
{
    /// <summary>
    /// Gets or sets the account billed.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the currency billed. It is the agreement's until something is billed, and stays from then on.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets how an agreement that doesn't say is collected: the site's default when its billing started.
    /// </summary>
    public AgreementCollectionMode DefaultCollectionMode { get; set; }

    /// <summary>
    /// Gets or sets how the agreement is collected now.
    /// </summary>
    public AgreementCollectionMode CollectionMode { get; set; }

    /// <summary>
    /// Gets or sets the first day billed. It is the agreement's start, unless the agreement was here before billing was or
    /// someone chose a later day: then what fell due before isn't billed (<see cref="Skipped"/>).
    /// </summary>
    public DateOnly BillFrom { get; set; }

    /// <summary>
    /// Gets or sets the recurring plan of each frequency and timing (<c>Month:Advance</c>), by plan id.
    /// </summary>
    public Dictionary<string, string> Plans { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets what was billed, and what waits to be.
    /// </summary>
    public List<AgreementBillingCharge> Charges { get; set; } = [];

    /// <summary>
    /// Gets or sets the invoices made, the latest last.
    /// </summary>
    public List<AgreementBillingInvoice> Invoices { get; set; } = [];

    /// <summary>
    /// Gets or sets the milestones whose invoice was let go of and that aren't marked billable again yet, each with that
    /// invoice.
    /// </summary>
    public Dictionary<string, string> MilestonesToRelease { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets what isn't billed because it was due before <see cref="BillFrom"/>.
    /// </summary>
    public List<AgreementBillingSkipped> Skipped { get; set; } = [];

    /// <summary>
    /// Gets or sets why part of the agreement can't be billed, ready to show, or <see langword="null"/>.
    /// </summary>
    public string Problem { get; set; }

    /// <summary>
    /// Gets or sets since when the agreement is to be charged automatically while its account has no default payment
    /// method, in UTC; <see langword="null"/> when nothing is missing.
    /// </summary>
    public DateTime? PaymentSetupMissingSinceUtc { get; set; }

    /// <summary>
    /// Gets or sets when the agreement, collected automatically until then, got another account to bill, in UTC. Nothing of
    /// it is charged since, whichever account it bills, until someone has the new account charged automatically;
    /// <see langword="null"/> otherwise.
    /// </summary>
    public DateTime? AccountChangedUtc { get; set; }

    /// <summary>
    /// Gets or sets since when an invoice of the agreement is overdue, in UTC; <see langword="null"/> when none is.
    /// </summary>
    public DateTime? OverdueSinceUtc { get; set; }

    /// <summary>
    /// Gets or sets whether, since the agreement last fell behind, an overdue invoice stopped being overdue without its money:
    /// it was voided, revised, credited, written off, deleted or given a later due date. Then the agreement is no longer
    /// overdue, but nobody paid all of it.
    /// </summary>
    public bool OverdueEndedUnpaid { get; set; }

    /// <summary>
    /// Gets or sets what the observers still have to be told.
    /// </summary>
    public List<AgreementBillingNotice> Notices { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the agreement ended and everything was billed and collected, so it is no longer looked at.
    /// </summary>
    public bool IsSettled { get; set; }

    /// <summary>
    /// Gets or sets when its billing started, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was last brought up to date, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
