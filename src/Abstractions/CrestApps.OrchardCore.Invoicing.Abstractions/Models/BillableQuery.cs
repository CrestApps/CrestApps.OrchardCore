using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// What billable work to list.
/// </summary>
public sealed class BillableQuery
{
    /// <summary>
    /// Gets or sets the customer the charges are for.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the currency of the invoice; a charge in another currency is not offered.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets whose time to list (the time source).
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the first day, in the site's time zone.
    /// </summary>
    public DateOnly? From { get; set; }

    /// <summary>
    /// Gets or sets the last day, in the site's time zone.
    /// </summary>
    public DateOnly? Through { get; set; }

    /// <summary>
    /// Gets or sets the hourly rate the time is billed at (the time source).
    /// </summary>
    public decimal? HourlyRate { get; set; }
}
