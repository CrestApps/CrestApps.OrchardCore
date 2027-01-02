namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>A work order and its visits.</summary>
public sealed record KpiWorkOrder(string Id, DateOnly? CompletedDate, IReadOnlyList<KpiVisit> Visits);
