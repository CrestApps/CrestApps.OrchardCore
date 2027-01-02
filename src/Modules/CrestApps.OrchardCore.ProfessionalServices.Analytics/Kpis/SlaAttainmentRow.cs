namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>Service-level attainment of one metric and priority.</summary>
public sealed record SlaAttainmentRow(string Metric, string Priority, int Completed, int Met, decimal? Percent);
