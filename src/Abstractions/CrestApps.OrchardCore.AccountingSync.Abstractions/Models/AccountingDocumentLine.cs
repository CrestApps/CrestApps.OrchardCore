namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// A line of an <see cref="AccountingDocument"/>.
/// </summary>
public sealed class AccountingDocumentLine
{
    /// <summary>
    /// Gets or sets the site's line id.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the quantity.
    /// </summary>
    public decimal Quantity { get; set; }

    /// <summary>
    /// Gets or sets the price of one unit, after line discounts.
    /// </summary>
    public decimal UnitPrice { get; set; }

    /// <summary>
    /// Gets or sets the line's amount before tax.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the line's tax.
    /// </summary>
    public decimal TaxAmount { get; set; }

    /// <summary>
    /// Gets or sets the item's id at the package.
    /// </summary>
    public string ItemExternalId { get; set; }

    /// <summary>
    /// Gets or sets the tax code's id at the package, or <see langword="null"/> for the package's default.
    /// </summary>
    public string TaxCodeExternalId { get; set; }

    /// <summary>
    /// Gets or sets whether the line is prepaid revenue posted to the deferred revenue item.
    /// </summary>
    public bool Deferred { get; set; }

    /// <summary>
    /// Gets or sets the first day of the service the line bills.
    /// </summary>
    public DateOnly? ServiceStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of the service the line bills.
    /// </summary>
    public DateOnly? ServiceEnd { get; set; }
}
