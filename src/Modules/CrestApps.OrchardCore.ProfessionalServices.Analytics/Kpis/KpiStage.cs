namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>A Time Tracker stage.</summary>
public sealed record KpiStage(string Id, bool Billable, bool CountsTowardUtilization);
