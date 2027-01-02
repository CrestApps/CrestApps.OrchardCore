namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>
/// A project with its budget and progress. <paramref name="ActualCost"/> and <paramref name="Forecast"/> (what it will
/// cost when it is done) are the project's own, as its page shows them.
/// </summary>
public sealed record KpiProject(
    string Id,
    string Account,
    string BillingMethod,
    DateOnly Start,
    decimal ContractValue,
    decimal BudgetCost,
    decimal PercentComplete,
    decimal BaselinePlannedPercent,
    decimal ActualCost = 0,
    decimal? Forecast = null,
    string Name = null);
