namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// One amount billed of an agreement. The charges that share a key add up to what that thing was billed for: a price
/// raised in the middle of a period adds a second one, days credited a negative one.
/// </summary>
public sealed class AgreementBillingCharge
{
    /// <summary>
    /// Gets or sets what is billed, such as a period of a recurring line or a closed period of an entitlement. It never
    /// changes.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the kind.
    /// </summary>
    public AgreementBillingChargeKind Kind { get; set; }

    /// <summary>
    /// Gets or sets what the invoice line says.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the quantity it was worked out with, which stays for the period whatever its source says later.
    /// </summary>
    public decimal Quantity { get; set; }

    /// <summary>
    /// Gets or sets the amount before tax, in the agreement's currency; negative when it is credited.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the first day it is for.
    /// </summary>
    public DateOnly? ServiceStart { get; set; }

    /// <summary>
    /// Gets or sets the last day it is for.
    /// </summary>
    public DateOnly? ServiceEnd { get; set; }

    /// <summary>
    /// Gets or sets whether it bills its whole period, however few days of it run: nothing of it is given back, and no other
    /// charge of the line covers a day of that period.
    /// </summary>
    public bool IsWhole { get; set; }

    /// <summary>
    /// Gets or sets the day it was due to be billed.
    /// </summary>
    public DateOnly DueDate { get; set; }

    /// <summary>
    /// Gets or sets the invoice, or <see langword="null"/> while it waits to be invoiced.
    /// </summary>
    public string InvoiceId { get; set; }

    /// <summary>
    /// Gets or sets the line of the invoice.
    /// </summary>
    public string LineId { get; set; }

    /// <summary>
    /// Gets or sets whether the amount was let go: a negative one that isn't credited, because the site doesn't credit
    /// unused days or nothing was left to credit, or a positive one that takes such an amount back, because the days run
    /// after all. The customer is asked for neither, so it counts in what the agreement comes to and not in what is billed.
    /// </summary>
    public bool IsWaived { get; set; }

    /// <summary>
    /// Gets or sets the credit note of an amount that is given back, or <see langword="null"/>.
    /// </summary>
    public string CreditNoteId { get; set; }

    /// <summary>
    /// Gets or sets whether the credit note is still a draft, so the customer is still asked for the amount.
    /// </summary>
    public bool IsDrafted { get; set; }

    /// <summary>
    /// Gets or sets when it was added, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
