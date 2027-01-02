namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// The orders of <see cref="ITimeEntryDefaultsProvider"/>.
/// </summary>
public static class TimeEntryDefaultsOrder
{
    /// <summary>
    /// A provider of the record the time is logged on, such as a ticket or a project task.
    /// </summary>
    public const int Subject = 0;

    /// <summary>
    /// A provider of the person, such as their default work role.
    /// </summary>
    public const int Person = 100;
}
