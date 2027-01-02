namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// A reason for an insight: its code and the figures that explain it. The card writes the sentence in the viewer's
/// language from them.
/// </summary>
public sealed class ProfessionalServicesInsightReason
{
    /// <summary>
    /// Gets or sets the reason's code, one of <see cref="ProfessionalServicesInsightReasons"/>.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets how much the reason matters.
    /// </summary>
    public ProfessionalServicesInsightSeverity Severity { get; set; }

    /// <summary>
    /// Gets or sets whether the reason holds money, so only people with
    /// <see cref="ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials"/> see it.
    /// </summary>
    public bool Financial { get; set; }

    /// <summary>
    /// Gets or sets the count the reason is about, such as the tickets of the latest days.
    /// </summary>
    public int? Count { get; set; }

    /// <summary>
    /// Gets or sets the figure the reason compares, such as the usual tickets or the share of the period gone.
    /// </summary>
    public decimal? Baseline { get; set; }

    /// <summary>
    /// Gets or sets the percent of the reason, such as the increase or the share used.
    /// </summary>
    public decimal? Percent { get; set; }

    /// <summary>
    /// Gets or sets an amount, such as a profit, in <see cref="Currency"/>.
    /// </summary>
    public decimal? Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency of <see cref="Amount"/>.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets a day, such as the last day of an agreement or the day an entitlement runs out.
    /// </summary>
    public DateOnly? Date { get; set; }

    /// <summary>
    /// Gets or sets the days the reason covers.
    /// </summary>
    public int? Days { get; set; }

    /// <summary>
    /// Gets or sets a name, such as an entitlement's.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the tickets the reason was counted from, so a person sees it only when they may see every one of
    /// them; <see langword="null"/> when the reason counts no ticket.
    /// </summary>
    public ProfessionalServicesInsightTicketEvidence Tickets { get; set; }
}
