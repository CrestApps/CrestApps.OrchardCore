namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>Recurring revenue at the start and the end of the period, what was added and what was lost.</summary>
public sealed record RecurringRevenueResult(decimal MrrAtStart, decimal NewMrr, decimal ChurnedMrr, decimal MrrAtEnd, decimal Arr, decimal? ChurnPercent);
