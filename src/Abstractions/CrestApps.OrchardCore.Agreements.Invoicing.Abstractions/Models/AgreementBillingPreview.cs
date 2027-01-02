using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// What an agreement will be invoiced for until a day, less what was billed already, and what isn't billed with why.
/// </summary>
public sealed class AgreementBillingPreview
{
    /// <summary>
    /// Gets or sets the agreement's ID.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the agreement's number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the agreement's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the agreement's status.
    /// </summary>
    public AgreementStatus Status { get; set; }

    /// <summary>
    /// Gets or sets who is billed.
    /// </summary>
    public PartyRef BillTo { get; set; }

    /// <summary>
    /// Gets or sets the currency billed, or <see langword="null"/> when the agreement has none.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets how its invoices are collected, or <see langword="null"/> when nothing of it can be billed.
    /// </summary>
    public AgreementCollectionMode? CollectionMode { get; set; }

    /// <summary>
    /// Gets or sets the first day billed, or <see langword="null"/> when nothing of it can be billed.
    /// </summary>
    public DateOnly? BillFrom { get; set; }

    /// <summary>
    /// Gets or sets whether its invoices are e-mailed to the customer when they are issued.
    /// </summary>
    public bool SendsInvoices { get; set; }

    /// <summary>
    /// Gets or sets the address its invoices are made out to, which is where they are sent.
    /// </summary>
    public string Email { get; set; }

    /// <summary>
    /// Gets the addresses that get a copy of its invoices.
    /// </summary>
    public IList<string> CopyTo { get; } = [];

    /// <summary>
    /// Gets the invoices an earlier billing made and left as drafts, which the next billing issues.
    /// </summary>
    public IList<AgreementBillingPreviewDraft> Drafts { get; } = [];

    /// <summary>
    /// Gets the invoices to come, in the order they fall due.
    /// </summary>
    public IList<AgreementBillingPreviewInvoice> Invoices { get; } = [];

    /// <summary>
    /// Gets what the agreement comes to and isn't billed, and why.
    /// </summary>
    public IList<AgreementBillingSkipped> Skipped { get; } = [];

    /// <summary>
    /// Gets what was billed for days that no longer run, and is credited.
    /// </summary>
    public IList<AgreementBillingPreviewCredit> Credits { get; } = [];

    /// <summary>
    /// Gets the invoices that were voided, whose charges aren't billed again unless someone asks.
    /// </summary>
    public IList<AgreementBillingInvoice> Voided { get; } = [];

    /// <summary>
    /// Gets why something can't be billed, ready to show.
    /// </summary>
    public IList<string> Problems { get; } = [];
}
