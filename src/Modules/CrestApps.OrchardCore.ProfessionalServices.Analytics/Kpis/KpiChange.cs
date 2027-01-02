namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>A change and the day it was implemented or backed out.</summary>
public sealed record KpiChange(string Id, DateOnly? ImplementedOn, bool BackedOut);
