namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>The health score of an account.</summary>
public sealed record AccountHealthRow(string Account, decimal? Score);
