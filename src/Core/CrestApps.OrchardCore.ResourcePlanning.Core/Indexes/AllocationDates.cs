namespace CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;

/// <summary>
/// Turns allocation dates into index columns: midnight UTC, so a date never moves with a time zone.
/// </summary>
public static class AllocationDates
{
    /// <summary>
    /// Gets the column value of a date.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <returns>The date at midnight UTC.</returns>
    public static DateTime ToColumn(DateOnly date)
        => date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
}
