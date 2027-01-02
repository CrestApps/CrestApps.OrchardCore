namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Models;

/// <summary>
/// The KPIs of one day: the month to date up to that day, computed for the whole site. One snapshot is kept per day.
/// </summary>
public sealed class ProfessionalServicesKpiSnapshot
{
    /// <summary>
    /// Gets or sets the ID of the snapshot.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the day, in the site's time zone, the snapshot is the month to date of.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets the UTC instant the day starts in the site's time zone, which the snapshot is filed under.
    /// </summary>
    public DateTime DayStartUtc { get; set; }

    /// <summary>
    /// Gets or sets the first day of the period the KPIs cover.
    /// </summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets when the snapshot was computed.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the KPIs by name (<see cref="ProfessionalServicesKpiNames"/>); an empty value had nothing to measure.
    /// </summary>
    public Dictionary<string, decimal?> Values { get; set; } = new(StringComparer.Ordinal);
}
