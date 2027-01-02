namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>The open tickets by age.</summary>
public sealed record BacklogAgingResult(int OpenTickets, IReadOnlyList<KpiBucket> Buckets);
