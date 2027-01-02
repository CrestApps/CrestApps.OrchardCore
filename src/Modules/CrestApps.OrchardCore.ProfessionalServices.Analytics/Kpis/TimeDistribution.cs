namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>The median and 90th percentile of completed timers of a metric.</summary>
public sealed record TimeDistribution(int Count, long? MedianSeconds, long? P90Seconds);
