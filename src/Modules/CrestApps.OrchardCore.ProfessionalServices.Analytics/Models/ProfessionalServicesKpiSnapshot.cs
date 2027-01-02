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

/// <summary>
/// The names of the KPIs a snapshot keeps.
/// </summary>
public static class ProfessionalServicesKpiNames
{
    public const string UtilizationPercent = nameof(UtilizationPercent);
    public const string SlaAttainmentPercent = nameof(SlaAttainmentPercent);
    public const string FirstResponseMedianMinutes = nameof(FirstResponseMedianMinutes);
    public const string ResolutionMedianMinutes = nameof(ResolutionMedianMinutes);
    public const string FirstContactResolutionPercent = nameof(FirstContactResolutionPercent);
    public const string CsatAverage = nameof(CsatAverage);
    public const string ReopenPercent = nameof(ReopenPercent);
    public const string OpenTickets = nameof(OpenTickets);
    public const string TimeApprovalCompliancePercent = nameof(TimeApprovalCompliancePercent);
    public const string ChangeSuccessPercent = nameof(ChangeSuccessPercent);
    public const string RealizationPercent = nameof(RealizationPercent);
    public const string Mrr = nameof(Mrr);
    public const string Arr = nameof(Arr);
    public const string ChurnPercent = nameof(ChurnPercent);
    public const string UnbilledWip = nameof(UnbilledWip);
    public const string Receivables = nameof(Receivables);
    public const string Dso = nameof(Dso);

    /// <summary>
    /// The service and delivery KPIs.
    /// </summary>
    public static IReadOnlyList<string> Operations { get; } =
    [
        UtilizationPercent,
        SlaAttainmentPercent,
        FirstResponseMedianMinutes,
        ResolutionMedianMinutes,
        FirstContactResolutionPercent,
        CsatAverage,
        ReopenPercent,
        OpenTickets,
        TimeApprovalCompliancePercent,
        ChangeSuccessPercent,
    ];

    /// <summary>
    /// The financial KPIs, seen only with <see cref="ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials"/>.
    /// </summary>
    public static IReadOnlyList<string> Financial { get; } =
    [
        RealizationPercent,
        Mrr,
        Arr,
        ChurnPercent,
        UnbilledWip,
        Receivables,
        Dso,
    ];
}
