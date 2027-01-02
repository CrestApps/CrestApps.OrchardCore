namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Models;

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
