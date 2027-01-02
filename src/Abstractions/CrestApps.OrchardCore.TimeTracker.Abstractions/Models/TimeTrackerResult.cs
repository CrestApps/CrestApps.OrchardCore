namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// The outcome of a change to someone's time.
/// </summary>
public sealed class TimeTrackerResult
{
    /// <summary>
    /// Gets or sets the entry as it is now.
    /// </summary>
    public TimeEntry Entry { get; set; }

    /// <summary>
    /// Gets or sets what stopped the change.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets whether the change was made.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;

    /// <summary>
    /// Makes a failed result.
    /// </summary>
    /// <param name="error">What stopped the change.</param>
    /// <returns>The result.</returns>
    public static TimeTrackerResult Fail(string error) => new() { Errors = [error] };
}
