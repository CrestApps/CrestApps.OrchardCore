namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// The tickets a reason was counted from: those created in a range, of an account or a desk, or of the whole site.
/// </summary>
public sealed class ProfessionalServicesInsightTicketEvidence
{
    /// <summary>
    /// Gets or sets the account of the tickets, or <see langword="null"/>.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the desk of the tickets, or <see langword="null"/>.
    /// </summary>
    public string DeskId { get; set; }

    /// <summary>
    /// Gets or sets the first instant of the range, in UTC.
    /// </summary>
    public DateTime FromUtc { get; set; }

    /// <summary>
    /// Gets or sets the instant after the range, in UTC.
    /// </summary>
    public DateTime ToUtc { get; set; }

    /// <summary>
    /// Gets or sets how many tickets were counted.
    /// </summary>
    public int Count { get; set; }
}
