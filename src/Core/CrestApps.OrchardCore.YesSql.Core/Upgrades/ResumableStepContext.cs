namespace CrestApps.OrchardCore.YesSql.Core.Upgrades;

/// <summary>
/// What a resumable step keeps between its runs.
/// </summary>
public sealed class ResumableStepContext
{
    /// <summary>
    /// Gets or sets where the step got to, such as the last document id it handled; empty on its first run.
    /// </summary>
    public string Cursor { get; set; }

    /// <summary>
    /// Gets or sets the data the step was asked with, by key, such as the schedules whose hours changed.
    /// </summary>
    public IDictionary<string, string> Data { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
}
