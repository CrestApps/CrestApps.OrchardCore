namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>A visit of a work order.</summary>
public sealed record KpiVisit(DateOnly Date, string Status)
{
    /// <summary>The status of a visit that didn't happen.</summary>
    public const string Cancelled = "Cancelled";
}
