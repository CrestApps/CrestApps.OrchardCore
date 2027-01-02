namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>Time approvals submitted on time.</summary>
public sealed record TimeApprovalComplianceResult(int Expected, int OnTime, int Late, int Missing, decimal? Percent);
