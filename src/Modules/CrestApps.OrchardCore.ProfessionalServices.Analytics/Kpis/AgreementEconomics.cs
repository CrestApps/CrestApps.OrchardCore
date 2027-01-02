namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>The revenue, time and costs of an agreement in the period, in the reporting currency.</summary>
public sealed record AgreementEconomics(
    string Agreement,
    decimal Revenue,
    long MinutesWorked,
    decimal? EffectiveHourlyRate,
    decimal LaborCost,
    decimal Expenses,
    decimal Parts,
    decimal Profit,
    decimal? MarginPercent);
