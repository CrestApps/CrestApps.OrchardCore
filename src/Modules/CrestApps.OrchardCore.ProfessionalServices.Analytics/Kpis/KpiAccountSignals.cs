namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>The health signals of an account.</summary>
public sealed record KpiAccountSignals(string Account, IReadOnlyDictionary<string, decimal> Signals);
