namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>Utilization per person and in total.</summary>
public sealed record UtilizationResult(IReadOnlyList<UtilizationRow> Staff, UtilizationRow Total);
