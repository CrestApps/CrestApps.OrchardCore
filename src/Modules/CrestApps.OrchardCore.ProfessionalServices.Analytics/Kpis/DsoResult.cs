namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>Days sales outstanding and receivables by days past due.</summary>
public sealed record DsoResult(decimal Receivables, decimal CreditSales, int DaysInPeriod, decimal? Dso, IReadOnlyList<KpiBucket> ArAging);
