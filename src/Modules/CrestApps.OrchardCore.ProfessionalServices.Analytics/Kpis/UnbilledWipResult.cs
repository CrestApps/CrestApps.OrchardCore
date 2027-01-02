namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>Approved billable items not on an invoice, by age.</summary>
public sealed record UnbilledWipResult(decimal Total, int Items, IReadOnlyList<KpiBucket> Buckets);
