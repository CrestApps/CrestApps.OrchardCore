namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// How the board groups dates into columns.
/// </summary>
public enum BoardGranularity
{
    /// <summary>One column a day.</summary>
    Day,

    /// <summary>One column a week, Monday first.</summary>
    Week,

    /// <summary>One column a month.</summary>
    Month,
}
