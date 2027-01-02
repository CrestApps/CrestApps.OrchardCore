namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The same hours on some days of the week, at the person's place.
/// </summary>
public sealed class HoursParametersWindow
{
    /// <summary>
    /// Gets or sets the days.
    /// </summary>
    public DayOfWeek[] Days { get; set; } = [];

    /// <summary>
    /// Gets or sets the first minute.
    /// </summary>
    public TimeOnly Opens { get; set; }

    /// <summary>
    /// Gets or sets the first minute that is too late.
    /// </summary>
    public TimeOnly Closes { get; set; }
}
