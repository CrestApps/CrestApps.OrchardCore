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
