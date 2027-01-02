namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>An approved time entry.</summary>
public sealed record KpiTimeEntry(string Id, string Staff, DateOnly Date, string Stage, long Minutes);
