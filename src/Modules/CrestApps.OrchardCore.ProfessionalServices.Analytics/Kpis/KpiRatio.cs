namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>A numerator, a denominator and the percent, <see langword="null"/> on a zero denominator.</summary>
public sealed record KpiRatio(long Numerator, long Denominator, decimal? Percent);
