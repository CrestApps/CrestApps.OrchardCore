namespace CrestApps.OrchardCore.YesSql.Core.Upgrades;

/// <summary>
/// The background tasks that became jobs, whose settings the jobs start with.
/// </summary>
public sealed class BackgroundTaskReplacementOptions
{
    /// <summary>
    /// Gets the full type name of the background task each job replaced, by the name of the job.
    /// </summary>
    public IDictionary<string, string> Tasks { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
