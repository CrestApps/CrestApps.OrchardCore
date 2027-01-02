namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

/// <summary>
/// The days of the week, Monday first, for the day checkboxes.
/// </summary>
public static class WeekDays
{
    /// <summary>
    /// Gets the days of the week, Monday first.
    /// </summary>
    public static IReadOnlyList<DayOfWeek> MondayFirst { get; } = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];
}
