namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>Earned value, estimate at completion and margins of a project.</summary>
public sealed record ProjectEconomicsResult(
    string Project,
    decimal BudgetAtCompletion,
    decimal ActualCost,
    decimal EarnedValue,
    decimal PlannedValue,
    decimal? Cpi,
    decimal? Spi,
    decimal? EstimateAtCompletion,
    decimal? EstimateToComplete,
    decimal? VarianceAtCompletion,
    decimal ContractValue,
    decimal? ForecastMargin,
    decimal? ForecastMarginPercent,
    decimal BilledToDate,
    decimal MarginToDate);
