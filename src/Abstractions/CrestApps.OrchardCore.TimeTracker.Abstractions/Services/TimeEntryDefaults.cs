namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// What a new time entry gets when it doesn't say: the work role and the stage.
/// </summary>
public sealed class TimeEntryDefaults
{
    /// <summary>
    /// Gets or sets the work role, or <see langword="null"/> when this provider has none.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets the stage, or <see langword="null"/> when this provider has none.
    /// </summary>
    public string StageId { get; set; }
}
