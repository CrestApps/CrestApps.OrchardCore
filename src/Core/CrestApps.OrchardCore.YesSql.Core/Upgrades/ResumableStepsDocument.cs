using OrchardCore.Data.Documents;

namespace CrestApps.OrchardCore.YesSql.Core.Upgrades;

/// <summary>
/// The pending resumable steps of a tenant.
/// </summary>
public sealed class ResumableStepsDocument : Document
{
    /// <summary>
    /// Gets or sets the pending steps, by name.
    /// </summary>
    public Dictionary<string, ResumableStepContext> Pending { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets whether the job that runs the steps turned its own schedule off because none was pending. The next
    /// request turns it on again. It isn't set when somebody else turned the schedule off, which is then kept.
    /// </summary>
    public bool IsJobPaused { get; set; }
}
