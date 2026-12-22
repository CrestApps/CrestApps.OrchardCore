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
    /// Gets or sets whether a negative amount was let go rather than credited, because the site doesn't credit unused days
    /// or nothing was left to credit.
    /// </summary>
    public bool IsWaived { get; set; }

    /// <summary>
    /// Gets or sets when it was added, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
