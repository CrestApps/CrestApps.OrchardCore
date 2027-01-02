namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>Utilization of one person.</summary>
public sealed record UtilizationRow(string Staff, long UtilizationMinutes, long CapacityMinutes, decimal? Percent);
