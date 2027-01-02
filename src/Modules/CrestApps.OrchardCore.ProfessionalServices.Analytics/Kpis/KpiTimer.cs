namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>
/// A service-level timer of a ticket, met or breached as Service Levels says: <paramref name="Met"/> when it ended
/// without a breach, <paramref name="Breached"/> also while it still runs. <paramref name="ElapsedSeconds"/> is empty
/// until it has a time.
/// </summary>
public sealed record KpiTimer(string Metric, bool Met, bool Breached, long? ElapsedSeconds, DateTime? EndedUtc);
