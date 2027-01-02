namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>A reporting period: two local days, both included.</summary>
public readonly record struct KpiPeriod(DateOnly Start, DateOnly End)
{
    /// <summary>Whether a day is in the period.</summary>
    public bool Contains(DateOnly day)
        => day >= Start && day <= End;

    /// <summary>Gets the number of days in the period.</summary>
    public int Days => End.DayNumber - Start.DayNumber + 1;
}

/// <summary>A numerator, a denominator and the percent, <see langword="null"/> on a zero denominator.</summary>
public sealed record KpiRatio(long Numerator, long Denominator, decimal? Percent);

/// <summary>Utilization of one person.</summary>
public sealed record UtilizationRow(string Staff, long UtilizationMinutes, long CapacityMinutes, decimal? Percent);

/// <summary>Utilization per person and in total.</summary>
public sealed record UtilizationResult(IReadOnlyList<UtilizationRow> Staff, UtilizationRow Total);

/// <summary>Service-level attainment of one metric and priority.</summary>
public sealed record SlaAttainmentRow(string Metric, string Priority, int Completed, int Met, decimal? Percent);

/// <summary>The median and 90th percentile of completed timers of a metric.</summary>
public sealed record TimeDistribution(int Count, long? MedianSeconds, long? P90Seconds);

/// <summary>First response and resolution times.</summary>
public sealed record ResponseResolutionResult(TimeDistribution FirstResponse, TimeDistribution Resolution);

/// <summary>A bucket of counts, with an amount where the bucket holds money.</summary>
public sealed record KpiBucket(string Bucket, int Count, decimal Amount);

/// <summary>The open tickets by age.</summary>
public sealed record BacklogAgingResult(int OpenTickets, IReadOnlyList<KpiBucket> Buckets);

/// <summary>CSAT: the average rating and the response rate.</summary>
public sealed record CsatResult(int SurveysSent, int Responses, decimal? AverageRating, decimal? ResponseRatePercent);

/// <summary>Billable realization.</summary>
public sealed record RealizationResult(long BillableMinutes, decimal StandardValue, decimal BilledAmount, decimal? Percent);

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

/// <summary>
/// The consumption of an entitlement in its period, in the unit of its kind (minutes for <c>Hours</c>), and the forecast
/// day it runs out, <see langword="null"/> when that isn't before the period ends.
/// </summary>
public sealed record EntitlementConsumptionResult(string Agreement, string Name, string Kind, decimal Allowance, decimal Used, decimal? ConsumptionPercent, int ElapsedDays, DateOnly? ForecastExhaustionDate);

/// <summary>Recurring revenue at the start and the end of the period, what was added and what was lost.</summary>
public sealed record RecurringRevenueResult(decimal MrrAtStart, decimal NewMrr, decimal ChurnedMrr, decimal MrrAtEnd, decimal Arr, decimal? ChurnPercent);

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

/// <summary>Approved billable items not on an invoice, by age.</summary>
public sealed record UnbilledWipResult(decimal Total, int Items, IReadOnlyList<KpiBucket> Buckets);

/// <summary>Days sales outstanding and receivables by days past due.</summary>
public sealed record DsoResult(decimal Receivables, decimal CreditSales, int DaysInPeriod, decimal? Dso, IReadOnlyList<KpiBucket> ArAging);

/// <summary>Time approvals submitted on time.</summary>
public sealed record TimeApprovalComplianceResult(int Expected, int OnTime, int Late, int Missing, decimal? Percent);

/// <summary>The health score of an account.</summary>
public sealed record AccountHealthRow(string Account, decimal? Score);
