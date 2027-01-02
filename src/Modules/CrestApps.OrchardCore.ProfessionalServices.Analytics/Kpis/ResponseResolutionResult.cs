namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>First response and resolution times.</summary>
public sealed record ResponseResolutionResult(TimeDistribution FirstResponse, TimeDistribution Resolution);
