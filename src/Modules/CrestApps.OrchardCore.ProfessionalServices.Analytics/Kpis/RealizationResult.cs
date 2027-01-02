namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>Billable realization.</summary>
public sealed record RealizationResult(long BillableMinutes, decimal StandardValue, decimal BilledAmount, decimal? Percent);
