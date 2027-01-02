namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// Totals of one person, for a day or for the whole range.
/// </summary>
public sealed class TimeTotalsRow
{
    /// <summary>
    /// Gets or sets the person.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the person's user name.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the day, when totals are by day.
    /// </summary>
    public DateOnly? Date { get; set; }

    /// <summary>
    /// Gets or sets the minutes in each category, after its factor, by category.
    /// </summary>
    public Dictionary<string, decimal> MinutesByCategory { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the minutes in each stage, by stage.
    /// </summary>
    public Dictionary<string, int> MinutesByStage { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets every tracked minute.
    /// </summary>
    public int TotalMinutes { get; set; }
}
