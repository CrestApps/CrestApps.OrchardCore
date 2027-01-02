namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>
/// The balance of an entitlement of an agreement in its current period: the allowance, what was used and the share used,
/// in the unit of its kind: minutes for <c>Hours</c>, a count for <c>Incidents</c>, the agreement's currency for
/// <c>Money</c>. The share is of everything available: the allowance, what was carried in and what was bought.
/// </summary>
public sealed record KpiEntitlementBalance(
    string Agreement,
    string Name,
    string Kind,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    decimal? Allowance,
    decimal? Used,
    decimal? UsedPercent);
