using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// Something a billable source offers to put on an invoice.
/// </summary>
public sealed class BillableCandidate
{
    /// <summary>
    /// Gets or sets the source's type, such as <c>charges</c> or <c>time</c>.
    /// </summary>
    public string Source { get; set; }

    public string Id { get; set; }

    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets when the work started, in UTC, for whoever counts its day in another time zone than
    /// <see cref="Date"/>; <see langword="null"/> when only the day is known.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the id of the entry it was cut from, when it is a piece of one; <see langword="null"/> otherwise.
    /// </summary>
    public string OriginId { get; set; }

    /// <summary>
    /// Gets or sets when the work was logged, or when an invoice that billed it last let it go, in UTC, for whoever counts
    /// work only for so long after it was done; <see langword="null"/> when it isn't known.
    /// </summary>
    public DateTime? LoggedUtc { get; set; }

    public DocumentLineKind Kind { get; set; }

    public string Description { get; set; }

    public decimal Quantity { get; set; }

    public string Unit { get; set; }

    public decimal UnitPrice { get; set; }

    public string Currency { get; set; }

    public string TaxCategoryCode { get; set; }

    /// <summary>
    /// Gets or sets the record the work was charged to, such as an agreement whose hours it uses, so a feature that bills
    /// that record can say it is covered (<see cref="Services.IBillableCoverage"/>); empty when there is none.
    /// </summary>
    public RecordRef ChargedTo { get; set; }
}
