namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>A person whose time is counted.</summary>
public sealed record KpiStaff(string Id, string WorkRole, long CapacityMinutes);
